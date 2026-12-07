using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Alta.Character;
using Alta.Chunks;
using Alta.Crafting;
using Alta.Inventory;
using Alta.Networking;
using Alta.Networking.Scripts.Player;
using Alta.Saving;
using Alta.Serialization;
using HarmonyLib;
using MelonLoader;
using UnityEngine;
using UnityEngine.InputSystem;

[assembly: MelonInfo(typeof(BackpackLocks.BackpackLocksMod), "Backpack Locks", "1.1.27", "Caleb")]
[assembly: MelonGame("Alta", "A Township Tale")]

namespace BackpackLocks
{
    public sealed class BackpackLocksMod : MelonMod
    {
        internal static MelonLogger.Instance Log;

        public override void OnInitializeMelon()
        {
            Log = LoggerInstance;
            try
            {
                SaveRegistration.Register();
                StaffAccess.Initialize();
                HarmonyInstance.PatchAll(typeof(BackpackLocksMod).Assembly);
                Log.Msg("Backpack Locks enabled.");
            }
            catch (Exception error)
            {
                HarmonyInstance.UnpatchSelf();
                Log.Error("Backpack Locks could not start: " + error);
            }
        }

        public override void OnUpdate()
        {
            if (NetworkSceneManager.IsServer) EquipmentLocks.ReleaseForeignBags();
            if (ApplicationManager.IsHeadless) return;
            LockVisual.ClearReleasedGrabs();
            if (BagSummonChannel.Get(PlayerController.Current) is BagSummonChannel channel &&
                Keyboard.current?.bKey.wasPressedThisFrame == true)
                channel.Request();
        }
    }

    [SaveStructure(typeof(BagLock), 1u)]
    public sealed class BagLockData : NewSaveData<BagLock, BagLockData>
    {
        public int Owner;
        public bool Locked;
    }

    [HarmonyPatch(typeof(SavingSystem), nameof(SavingSystem.Reinitialize))]
    internal static class SaveRegistration
    {
        internal static void Postfix() => Register();

        internal static void Register()
        {
            var byType = AccessTools.StaticFieldRefAccess<Dictionary<Type, SavingSystem.SavingSetup>>(
                typeof(SavingSystem), "savingSetups");
            var byHash = AccessTools.StaticFieldRefAccess<Dictionary<uint, SavingSystem.SavingSetup>>(
                typeof(SavingSystem), "savingTypes");
            if (byType.ContainsKey(typeof(BagLock))) return;

            var setup = new SavingSystem.SavingSetup(typeof(BagLock));
            if (byHash.ContainsKey(setup.Hash))
                throw new InvalidOperationException("Backpack lock save type hash is in use.");
            setup.Add(1u, typeof(BagLockData));
            setup.FinishInitialization(byType);
            if (setup.Save == null) throw new InvalidOperationException("Backpack lock save serializer is unavailable.");
            byType.Add(typeof(BagLock), setup);
            byHash.Add(setup.Hash, setup);
            SavingSystem.LatestChunkVersioning.Add(setup.Hash, setup.LatestVersion);
        }
    }

    [SavingInfo("BackpackLocks.BagLock", isTag: true)]
    public sealed class BagLock : MonoBehaviour, ISavable<BagLockData>
    {
        // This message is scoped to backpack entities on the supported game build.
        private const EntityMessageType Message = (EntityMessageType)239;
        private Pickup bag;
        private MethodSync sync;
        private LockVisual visual;
        private float nextToggle;

        internal int Owner { get; private set; }
        internal bool Locked { get; private set; }
        internal bool Ready { get; private set; }
        internal Pickup Bag => bag;

        internal static bool IsSatchel(Pickup pickup) => pickup != null && pickup.Item != null &&
            pickup.Item.Hash == 52401u && pickup.Item.name == "Satchel";

        internal static bool IsBackpack(Pickup pickup) => pickup != null && pickup.Item != null &&
            (IsSatchel(pickup) || (pickup.Item.Hash == 19888u && pickup.Item.name == "Modular Bag (Obsolete)") ||
                pickup.Item.Tags.Exists(tag => tag != null && tag.name == "Bag"));

        internal static bool IsWornSatchel(Pickup pickup, PlayerController owner) => IsSatchel(pickup) &&
            owner is PlayerCharacter wearer && pickup.Dock != null && pickup.Dock.PlayerController == owner &&
            wearer.BeltDocks != null && wearer.BeltDocks.Contains(pickup.Dock);

        internal static int Account(IPlayer player) => player?.UserInfo?.Identifier ?? 0;

        internal static int Account(Interactor hand) => Account(hand?.Controller?.PlayerController?.NetworkPlayer);

        internal void Bind(Pickup pickup)
        {
            if (sync != null) return;
            bag = pickup;
            sync = new MethodSync(bag.Entity, Message, SyncState);
            if (NetworkSceneManager.IsServer)
            {
                if (Owner > 0) BagSummon.Track(this);
                CheckWearer(bag.Dock);
                EquipmentLocks.CheckNet(this, bag.Dock);
                Ready = true;
            }
            else
            {
                visual = new LockVisual(bag, this);
            }
        }

        internal void CheckWearer(PickupDock dock)
        {
            if (!NetworkSceneManager.IsServer || bag == null || dock == null || !dock.IsOwnedByPlayer ||
                !(dock.PlayerController is PlayerCharacter wearer)) return;

            bool worn = (wearer.BackDocks != null && wearer.BackDocks.Contains(dock)) ||
                (IsSatchel(bag) && wearer.BeltDocks != null && wearer.BeltDocks.Contains(dock));
            int account = Account(wearer.NetworkPlayer);
            if (Owner > 0)
            {
                if (bag.Dock != dock) return;
                // An unlocked bag worn by another player becomes theirs. A locked bag
                // is only worn by its owner or staff, and staff do not take it over.
                if (worn && !Locked && account > 0 && account != Owner)
                {
                    BackpackLocksMod.Log.Msg($"BACKPACK_OWNER_CHANGED bag={bag.Entity?.Identifier} from={Owner} to={account}");
                    Store(account, true);
                    Ready = true;
                    sync?.SendToChunks();
                    return;
                }
                EquipmentLocks.CheckExisting(this, wearer);
                return;
            }
            if (!worn || account <= 0) return;
            Store(account, true);
            Ready = true;
            sync?.SendToChunks();
        }

        private void Store(int owner, bool locked)
        {
            Owner = owner;
            Locked = owner > 0 && locked;
            if (owner > 0)
            {
                SavableCache.RegisterAdditional(GetComponent<NetworkEntity>(), this);
                if (bag != null && NetworkSceneManager.IsServer)
                {
                    BagSummon.Track(this);
                    EquipmentLocks.CheckNet(this, bag.Dock);
                }
            }
            else if (NetworkSceneManager.IsServer) BagSummon.Untrack(this);
        }

        internal void CompleteSale(int buyer)
        {
            Store(buyer, false);
            sync?.SendToChunks();
        }

        internal void CopyFrom(BagLock previous)
        {
            Store(previous.Owner, previous.Locked);
            sync?.SendToChunks();
        }

        internal void SendState(Player player)
        {
            if (!Ready || sync == null || !IsBackpack(bag) || bag.gameObject != gameObject) return;
            CheckWearer(bag.Dock);
            sync.SendToPlayer(player);
        }

        internal void Request(bool locked, PlayerController player)
        {
            if (NetworkSceneManager.IsServer)
            {
                if (NetworkSceneManager.IsLocalTest) ApplyRequest(player?.NetworkPlayer, locked);
                return;
            }
            InternalMessage.SendToServer(bag.Entity, Message, (_, stream) => stream.SerializeBool(ref locked),
                NetworkEntity.SyncChannel);
        }

        private void SyncState(IPlayer player, Stream stream)
        {
            if (NetworkSceneManager.IsServer)
            {
                if (stream.IsWriting)
                {
                    int owner = Owner;
                    bool locked = Locked;
                    stream.SerializeInteger(ref owner);
                    stream.SerializeBool(ref locked);
                }
                else
                {
                    bool locked = false;
                    stream.SerializeBool(ref locked);
                    ApplyRequest(player, locked);
                }
                return;
            }

            if (stream.IsReadingOnRemoteClient())
            {
                int owner = 0;
                bool locked = false;
                stream.SerializeInteger(ref owner);
                stream.SerializeBool(ref locked);
                Owner = owner;
                Locked = locked;
                Ready = true;
            }
        }

        private void ApplyRequest(IPlayer player, bool locked)
        {
            if (!(player is Player sender) || !(sender.PlayerController is PlayerController wearer) ||
                !wearer.IsAlive || wearer.IsDowned || wearer.IsSpirit || !ReferenceEquals(wearer.NetworkPlayer, player) ||
                bag == null || Time.realtimeSinceStartup < nextToggle) return;
            int account = Account(player);
            if (account <= 0) return;
            // Staff may lock or unlock any player's bag. The bag keeps its owner.
            bool staff = Owner > 0 && Owner != account && StaffAccess.CanBypass(account);
            if (Owner > 0 && Owner != account && !staff) return;
            bool held = bag.Interactors.Any(hand => hand != null && hand.Controller?.PlayerController == wearer);
            if (Owner == 0 && !held) return;
            if (!held && (bag.IsInteractedWith || (bag.IsDocked && !IsWornSatchel(bag, wearer)) ||
                (!HandNearBag(wearer.LeftController) && !HandNearBag(wearer.RightController)))) return;
            if ((Owner == account || staff) && Locked == locked) return;

            nextToggle = Time.realtimeSinceStartup + 0.25f;
            if (staff)
            {
                BackpackLocksMod.Log.Msg($"BACKPACK_STAFF_TOGGLE bag={bag.Entity?.Identifier} owner={Owner} staff={account} locked={locked}");
                Store(Owner, locked);
            }
            else
            {
                Store(account, Owner == 0 || locked);
            }
            sync.SendToChunks();
        }

        private bool HandNearBag(Controller controller) => controller != null && controller.Interactor != null &&
            controller.Interactor.InteractionPoint != null &&
            (controller.Interactor.InteractionPoint.position - bag.transform.position).sqrMagnitude <= 0.85f * 0.85f;

        public BagLockData Save(ISerializeChildren children) => new BagLockData { Owner = Owner, Locked = Locked };

        public void Load(BagLockData data, ISerializeChildren children) => Store(data.Owner, data.Locked);

        private void OnDestroy()
        {
            BagSummon.Untrack(this);
            EquipmentLocks.Untrack(this);
            visual?.Remove();
        }

        private void LateUpdate()
        {
            if (NetworkSceneManager.IsLocalTest && !ApplicationManager.IsHeadless && bag != null && visual == null)
                visual = new LockVisual(bag, this);
            visual?.Update();
        }
    }

    internal static class AccessRules
    {
        // A side pouch is fastened by a crafting joint. Its contents first travel
        // through a pickup dock to the pouch, then through the joint to the bag.
        internal static bool Allows(NetworkEntity entity, int account)
        {
            for (int depth = 0; entity != null && depth < 24; depth++)
            {
                NetworkEntity root = entity.PrefabRoot != null ? entity.PrefabRoot : entity;
                var state = root.GetComponent<BagLock>();
                if (state != null && state.Locked && account != state.Owner && !StaffAccess.CanBypass(account)) return false;
                var craftingPart = root.CommonPickup?.CraftingPart ?? root.GetComponent<CraftingPart>();
                entity = craftingPart?.ConnectedTo?.Entity ?? root.CommonPickup?.Dock?.Entity ??
                    (root.IsInitialized ? root.ChunkingParent : null);
            }
            return entity == null;
        }

        internal static bool AllowsInteraction(Interactable target, int account)
        {
            if (target == null) return true;
            return Allows(target.Entity, account) &&
                (!(target is PickupDock dock) || dock.DockedPickup == null || Allows(dock.DockedPickup.Entity, account));
        }
    }

    [HarmonyPatch]
    internal static class BackpackHooks
    {
        [HarmonyPostfix, HarmonyPatch(typeof(Pickup), nameof(Pickup.Initialize))]
        private static void Bind(Pickup __instance)
        {
            if (!BagLock.IsBackpack(__instance)) return;
            var state = __instance.GetComponent<BagLock>() ?? __instance.gameObject.AddComponent<BagLock>();
            state.Bind(__instance);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Pickup), nameof(Pickup.OnConnected))]
        private static void Send(Pickup __instance, Player player)
        {
            if (NetworkSceneManager.IsServer) __instance.GetComponent<BagLock>()?.SendState(player);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Pickup), "OnUndocked")]
        private static void BeforeUndock(Pickup __instance, PickupDock dock) => AfterDock(__instance, dock);

        [HarmonyPostfix, HarmonyPatch(typeof(Pickup), "OnDocked")]
        private static void AfterDock(Pickup __instance, PickupDock dock)
        {
            if (!NetworkSceneManager.IsServer) return;
            var state = __instance.GetComponent<BagLock>();
            if (state == null) return;
            state.CheckWearer(dock);
            EquipmentLocks.CheckNet(state, dock);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(PickupDock), "UpdatePlayerOwnership")]
        private static void BackDockReady(PickupDock __instance)
        {
            if (NetworkSceneManager.IsServer && __instance.DockedPickup != null)
                __instance.DockedPickup.GetComponent<BagLock>()?.CheckWearer(__instance);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Pickup), nameof(Pickup.ReplacedWith))]
        private static void TransferLock(Pickup __instance, NetworkEntity entity)
        {
            if (!NetworkSceneManager.IsServer || entity == null || !BagLock.IsBackpack(entity.CommonPickup)) return;
            var previous = __instance.GetComponent<BagLock>();
            if (previous == null || previous.Owner <= 0) return;
            var replacement = entity.GetComponent<BagLock>() ?? entity.gameObject.AddComponent<BagLock>();
            replacement.CopyFrom(previous);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Interactable), nameof(Interactable.AssessInteraction))]
        private static bool Assess(Interactable __instance, Interactor interactor, ref float score, ref bool __result)
        {
            if (!AccessRules.AllowsInteraction(__instance, BagLock.Account(interactor)))
            {
                score = 0f;
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Interactable), nameof(Interactable.CheckInteractAllowedAndReplace))]
        private static bool Check(Interactable __instance, Interactor interactor, ref bool __result)
        {
            if (!NetworkSceneManager.IsServer && interactor != null && !interactor.IsLocal) return true;
            if (AccessRules.AllowsInteraction(__instance, BagLock.Account(interactor))) return true;
            __result = false;
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(PickupDock), nameof(PickupDock.CheckAllowed),
            new[] { typeof(Interactor), typeof(Pickup), typeof(int), typeof(PickupDock) },
            new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out })]
        private static bool CheckDock(PickupDock __instance, Interactor interactor, Pickup pickup,
            ref PickupDock finalDock, ref PickupDock.AllowedResult __result)
        {
            // Null means a native operation such as restoring a save. Network requests
            // have their sender checked separately, even without a hand in the packet.
            if (interactor == null) return true;
            int account = BagLock.Account(interactor);
            if (EquipmentLocks.AllowsDock(pickup, __instance) && AccessRules.Allows(__instance.Entity, account) &&
                AccessRules.Allows(pickup?.Entity, account)) return true;
            finalDock = __instance;
            __result = PickupDock.AllowedResult.FilterFail;
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(PickupContainer), "HandlePouchRequest")]
        private static bool CheckPouch(PickupContainer __instance, Controller controller, PickupDock ___dock)
        {
            int account = BagLock.Account(controller?.PlayerController?.NetworkPlayer);
            return AccessRules.Allows(__instance.Entity, account) && AccessRules.AllowsInteraction(___dock, account);
        }
    }

    [HarmonyPatch]
    internal static class IncomingRequests
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(Interactor), "SyncStart");
            yield return AccessTools.DeclaredMethod(typeof(Interactor), "SyncStartGrabPoint");
            yield return AccessTools.DeclaredMethod(typeof(PickupDocker), "RequestDock");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
            ILGenerator generator, MethodBase original)
        {
            var code = instructions.ToList();
            Type request = original.GetParameters()[2].ParameterType;
            MethodInfo serialize = AccessTools.DeclaredMethod(request, "Serialize");
            int index = code.FindIndex(instruction => instruction.Calls(serialize));
            if (index < 0 || index + 1 == code.Count)
                throw new InvalidOperationException("Cannot locate the request guard in " + original.Name);

            // Check the decoded target before the native method relays or mutates it.
            Label proceed = generator.DefineLabel();
            code[index + 1].labels.Add(proceed);
            code.InsertRange(index + 1, new[] {
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Ldarg_2), new CodeInstruction(OpCodes.Ldarg_3),
                new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(IncomingRequests), "Allow" + original.Name)),
                new CodeInstruction(OpCodes.Brtrue, proceed), new CodeInstruction(OpCodes.Ret)
            });
            return code;
        }

        private static bool AllowSyncStart(Interactor hand, IPlayer player, Stream stream, InteractArguments args) =>
            AllowGrab(hand, player, stream, args.Target);

        private static bool AllowSyncStartGrabPoint(Interactor hand, IPlayer player, Stream stream, GrabPointArguments args) =>
            AllowGrab(hand, player, stream, args.Target);

        private static bool AllowGrab(Interactor hand, IPlayer player, Stream stream, uint target)
        {
            if (!stream.IsReadingOnServerNonLocalTest()) return true;
            var entity = hand.Entity.Scene.GetEntity(target);
            int account = BagLock.Account(player);
            return AccessRules.Allows(entity, account) && AccessRules.AllowsInteraction(entity?.CommonInteractable, account);
        }

        private static readonly AccessTools.FieldRef<PickupDocker, Pickup> GetPickup =
            AccessTools.FieldRefAccess<PickupDocker, Pickup>("pickup");

        private static bool AllowRequestDock(PickupDocker docker, IPlayer player, Stream stream, RequestDockArguments args)
        {
            if (!stream.IsReadingOnServerNonLocalTest()) return true;
            Pickup pickup = GetPickup(docker);
            int account = BagLock.Account(player);
            if (!AccessRules.Allows(pickup.Entity, account)) return false;
            if (!args.IsDocking) return true;
            var destination = pickup.Entity.Scene.GetEntity(args.Dock);
            if (!AccessRules.Allows(destination, account)) return false;
            // A regular docking request still reaches CheckAllowed, which returns
            // the native correction to a client that predicted the dock.
            if (EquipmentLocks.AllowsDock(pickup, destination?.GetComponent<PickupDock>())) return true;
            var controller = pickup.Entity.Scene.GetEntity(args.Interactor)?.GetComponent<Controller>();
            return controller?.Interactor != null && ReferenceEquals(controller.PlayerController?.NetworkPlayer, player);
        }
    }
}
