using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Alta.Carpentry;
using Alta.Crafting;
using Alta.Inventory;
using Alta.Networking;
using Alta.Networking.Scripts.Player;
using Alta.Serialization;
using HarmonyLib;

namespace BackpackLocks
{
    [HarmonyPatch]
    internal static class PouchAccess
    {
        [HarmonyPrefix, HarmonyPatch(typeof(PickupContainer), "MoveQuantity", new[] { typeof(IPlayer), typeof(uint) })]
        private static bool CheckTransfer(PickupContainer __instance, IPlayer player, uint otherDockIdentifier, PickupDock ___dock)
        {
            if (!NetworkSceneManager.IsServer) return true;
            int account = BagLock.Account(player ?? (NetworkSceneManager.IsLocalTest ? PlayerController.Current?.NetworkPlayer : null));
            var destination = __instance.Entity.Scene.GetEntity(otherDockIdentifier)?.GetComponent<PickupDock>();
            if (AccessRules.Allows(__instance.Entity, account) && AccessRules.AllowsInteraction(___dock, account) &&
                AccessRules.AllowsInteraction(destination, account)) return true;

            if (player != null)
            {
                ___dock?.SyncQuantity?.SendToPlayer(player);
                destination?.SyncQuantity?.SendToPlayer(player);
            }
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(DecraftingComponent), "TryDecraft")]
        private static bool CheckDecraft(ChiselingTool tool, CraftingPart ___currentPart)
        {
            int account = BagLock.Account(tool?.RegisteredTool?.Pickup?.LastPlayerInteractor?.NetworkPlayer);
            return AccessRules.Allows(___currentPart?.Entity, account);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(JointSlot), "SyncInsert")]
        private static bool CheckRemoteInsert(JointSlot __instance, IPlayer player, Stream stream)
        {
            if (!stream.IsReadingOnServerNonLocalTest() || AccessRules.Allows(__instance.Entity, BagLock.Account(player)))
                return true;

            bool disconnecting = false;
            bool playingEffects = false;
            stream.SerializeBool(ref disconnecting);
            stream.SerializeBool(ref playingEffects);
            if (!disconnecting)
            {
                uint identifier = 0;
                stream.SerializeEntityIdentifier(ref identifier);
            }
            return false;
        }
    }

    [HarmonyPatch]
    internal static class PouchRequests
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(LongHoldInteractable), "SyncInteract");
            yield return AccessTools.DeclaredMethod(typeof(CraftingPart), "AttemptCraft", new[] { typeof(IPlayer), typeof(Stream), typeof(uint) });
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
            ILGenerator generator, MethodBase original)
        {
            var code = instructions.ToList();
            MethodInfo deserialize = AccessTools.DeclaredMethod(typeof(StreamEntityExtensions), "SerializeEntityIdentifier");
            int afterDecode = code.FindIndex(instruction => instruction.Calls(deserialize)) + 1;
            if (afterDecode == 0 || afterDecode >= code.Count)
                throw new InvalidOperationException("Cannot locate attachment request guard in " + original.Name);

            Label proceed = generator.DefineLabel();
            code[afterDecode].labels.Add(proceed);
            bool craft = original.DeclaringType == typeof(CraftingPart);
            var guard = new List<CodeInstruction> {
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Ldarg_2), new CodeInstruction(craft ? OpCodes.Ldarg_3 : OpCodes.Ldc_I4_0),
                new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(PouchRequests), nameof(Allows))),
                new CodeInstruction(OpCodes.Brtrue, proceed), new CodeInstruction(OpCodes.Ret)
            };
            code.InsertRange(afterDecode, guard);
            return code;
        }

        private static bool Allows(NetworkEntityBehaviour source, IPlayer player, Stream stream, uint destination)
        {
            if (!stream.IsReadingOnServerNonLocalTest()) return true;
            int account = BagLock.Account(player);
            return AccessRules.Allows(source.Entity, account) &&
                (destination == 0 || AccessRules.Allows(source.Entity.Scene.GetEntity(destination), account));
        }
    }
}
