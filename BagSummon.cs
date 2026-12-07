using System.Collections.Generic;
using System.Threading.Tasks;
using Alta.Character;
using Alta.Inventory;
using Alta.Networking;
using Alta.Networking.Scripts.Player;
using Alta.Serialization;
using HarmonyLib;
using UnityEngine;

namespace BackpackLocks
{
    internal enum SummonResult
    {
        Ready,
        Returned,
        Unavailable,
        Obstructed
    }

    internal static class BagSummon
    {
        internal const float RangeMeters = 18f;
        private static readonly HashSet<BagLock> Tracked = new HashSet<BagLock>();

        internal static void Track(BagLock state) => Tracked.Add(state);

        internal static void Untrack(BagLock state) => Tracked.Remove(state);

        internal static bool InRange(float distanceSquared) => distanceSquared <= RangeMeters * RangeMeters;

        internal static SummonResult ReturnClosest(PlayerCharacter player, int owner)
        {
            Pickup nearest = null;
            float nearestDistance = RangeMeters * RangeMeters;
            Vector3 origin = player.RealFeetPosition;
            foreach (BagLock state in Tracked)
            {
                if (state == null || state.Owner != owner || !CanReturn(state.Bag, player.Entity)) continue;
                Pickup bag = state.Bag;
                float distance = (bag.transform.position - origin).sqrMagnitude;
                if (!InRange(distance) || distance > nearestDistance ||
                    (distance == nearestDistance && nearest != null && bag.Entity.Identifier > nearest.Entity.Identifier)) continue;
                nearest = bag;
                nearestDistance = distance;
            }

            if (nearest == null) return SummonResult.Unavailable;

            foreach (PickupDock dock in player.BackDocks)
            {
                if (dock == null || dock.PlayerController != player || dock.QuantityStored != 0 || dock.HasDockedPickup) continue;
                if (nearest.DockInto(null, dock, 1, isInstantMovementForced: true) == PickupDock.AllowedResult.Ok &&
                    nearest.IsDocked) return SummonResult.Returned;
            }

            return TryPlaceNear(nearest, player) ? SummonResult.Returned : SummonResult.Obstructed;
        }

        internal static bool TryPlaceNear(Pickup bag, PlayerCharacter player)
        {
            Vector3 forward = Vector3.ProjectOnPlane(player.Head.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.001f) forward = player.transform.forward;
            forward.Normalize();
            if (!TryDropPosition(player.RealFeetPosition, forward, out Vector3 destination)) return false;

            Rigidbody body = bag.Rigidbody;
            Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up);
            if (!body.isKinematic)
            {
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.position = destination;
            body.rotation = rotation;
            bag.transform.SetPositionAndRotation(destination, rotation);
            body.WakeUp();
            bag.Entity.ForcePositionSync();
            return true;
        }

        private static bool CanReturn(Pickup bag, NetworkEntity player) =>
            bag != null && bag.isActiveAndEnabled && bag.Rigidbody != null && !bag.IsDocked &&
            !bag.IsInteractedWith && bag.Interactors.Count == 0 && bag.Entity != null && bag.Entity.IsInitialized &&
            !bag.Entity.IsBeingDestroyed && bag.Entity.Chunk != null && ReferenceEquals(bag.Entity.Scene, player.Scene);

        private static bool TryDropPosition(Vector3 feet, Vector3 forward, out Vector3 destination)
        {
            const float reach = 0.85f;
            const float clearance = 0.27f;
            Vector3 start = feet + Vector3.up * 0.93f;
            int solid = LayerMask.GetMask("Default", "Terrain", "Ground", "Wall", "BlockTeleport", "TerrainWallOnly", "DefaultOnly");
            foreach (float angle in new[] { 0f, 55f, -55f })
            {
                Vector3 direction = Quaternion.AngleAxis(angle, Vector3.up) * forward;
                Vector3 point = start + direction * reach;
                if (!Physics.SphereCast(start, clearance, direction, out _, reach, solid, QueryTriggerInteraction.Ignore) &&
                    !Physics.CheckSphere(point, clearance, solid, QueryTriggerInteraction.Ignore) &&
                    Physics.Raycast(point, Vector3.down, 1.45f, solid, QueryTriggerInteraction.Ignore))
                {
                    destination = point;
                    return true;
                }
            }

            destination = default;
            return false;
        }
    }

    internal sealed class BagSummonChannel : MonoBehaviour
    {
        private const EntityMessageType Message = (EntityMessageType)240;
        private const EntityMessageType StaffMessage = (EntityMessageType)241;
        private PlayerCharacter character;
        private float nextRequest;
        private bool serverReady;
        private Player staffRecipient;
        private float nextStaffUpdate;
        private bool announcedStaff;
        private float nextRoleLookup;
        private float roleExpires;
        private Task<bool> roleLookup;
        private bool lastKnownRole;
        private bool loggedRole;

        internal bool ClientStaffAllowed { get; private set; }

        internal static BagSummonChannel Get(PlayerController player) =>
            player != null ? player.GetComponent<BagSummonChannel>() : null;

        internal bool IsAvailable => serverReady || NetworkSceneManager.IsLocalTest;

        internal bool CanRequest => IsAvailable && character != null && character.IsAlive && !character.IsDowned && !character.IsSpirit;

        internal void Initialize(PlayerCharacter player)
        {
            character = player;
            character.Entity.MessageHandler.SetHandler(Message, Receive);
            character.Entity.MessageHandler.SetHandler(StaffMessage, ReceiveStaff);
        }

        internal void Announce(Player player)
        {
            if (NetworkSceneManager.IsServer && !NetworkSceneManager.IsLocalTest &&
                ReferenceEquals(player, character.NetworkPlayer))
            {
                staffRecipient = player;
                Update();
                Reply(player, SummonResult.Ready);
            }
        }

        internal bool ServerStaffAllowed(int account)
        {
            if (account <= 0 || BagLock.Account(character?.NetworkPlayer) != account) return false;
            if (StaffAccess.IsConfiguredStaff(account)) return true;
            float now = Time.realtimeSinceStartup;
            if (roleLookup != null && roleLookup.IsCompleted)
            {
                bool role = roleLookup.Status == TaskStatus.RanToCompletion && roleLookup.Result;
                if (!loggedRole || role != lastKnownRole)
                {
                    loggedRole = true;
                    BackpackLocksMod.Log.Msg($"BACKPACK_STAFF_LOOKUP account={account} staff={role} status={roleLookup.Status}");
                }
                lastKnownRole = role;
                roleExpires = now + 30f;
                roleLookup = null;
            }
            if (roleLookup == null && now >= nextRoleLookup)
            {
                nextRoleLookup = now + 15f;
                roleLookup = StaffAccess.FetchRole(account);
            }
            return lastKnownRole && now < roleExpires;
        }

        private void Update()
        {
            if (staffRecipient == null || !ReferenceEquals(staffRecipient, character.NetworkPlayer) ||
                Time.realtimeSinceStartup < nextStaffUpdate) return;
            nextStaffUpdate = Time.realtimeSinceStartup + 2f;
            bool allowed = ServerStaffAllowed(BagLock.Account(staffRecipient));
            if (allowed == announcedStaff) return;
            announcedStaff = allowed;
            BackpackLocksMod.Log.Msg($"BACKPACK_STAFF account={BagLock.Account(staffRecipient)} allowed={allowed}");
            InternalMessage.SendToPlayers(character.Entity, StaffMessage,
                (_, stream) => stream.SerializeBool(ref allowed), NetworkEntity.SyncChannel, new IPlayer[] { staffRecipient });
        }

        private void ReceiveStaff(IPlayer _, Stream stream)
        {
            if (stream.IsReadingOnRemoteClient() && character.IsLocalPlayer)
            {
                bool allowed = false;
                stream.SerializeBool(ref allowed);
                ClientStaffAllowed = allowed;
            }
        }

        internal void Request()
        {
            if (!CanRequest || !character.IsLocalPlayer) return;
            if (NetworkSceneManager.IsLocalTest)
            {
                HandleRequest(character.NetworkPlayer);
            }
            else if (!NetworkSceneManager.IsServer)
            {
                InternalMessage.SendToServer(character.Entity, Message, (_, __) => { }, NetworkEntity.SyncChannel);
            }
        }

        private void Receive(IPlayer sender, Stream stream)
        {
            if (stream.IsReadingOnServerNonLocalTest())
            {
                HandleRequest(sender);
            }
            else if (stream.IsReadingOnRemoteClient())
            {
                int response = 0;
                stream.SerializeInteger(ref response, (int)SummonResult.Ready, (int)SummonResult.Obstructed);
                serverReady = true;
                if (character.IsLocalPlayer) Show((SummonResult)response);
            }
        }

        private void HandleRequest(IPlayer sender)
        {
            if (sender == null || !ReferenceEquals(character.NetworkPlayer, sender) || !character.IsAlive ||
                character.IsDowned || character.IsSpirit || character.Head == null || Time.realtimeSinceStartup < nextRequest) return;
            int owner = BagLock.Account(sender);
            if (owner <= 0) return;

            nextRequest = Time.realtimeSinceStartup + 1f;
            SummonResult result = BagSummon.ReturnClosest(character, owner);
            if (NetworkSceneManager.IsLocalTest) Show(result);
            else Reply(sender, result);
        }

        private void Reply(IPlayer player, SummonResult result)
        {
            int response = (int)result;
            InternalMessage.SendToPlayers(character.Entity, Message,
                (_, stream) => stream.SerializeInteger(ref response, (int)SummonResult.Ready, (int)SummonResult.Obstructed),
                NetworkEntity.SyncChannel, new[] { player });
        }

        private void Show(SummonResult result)
        {
            switch (result)
            {
                case SummonResult.Returned:
                    character.MessageDisplay?.Display("Backpack summoned.");
                    break;
                case SummonResult.Unavailable:
                    character.MessageDisplay?.Display("No dropped backpack of yours within 18 m.");
                    break;
                case SummonResult.Obstructed:
                    character.MessageDisplay?.Display("Make space nearby to summon your backpack.");
                    break;
            }
        }
    }

    [HarmonyPatch]
    internal static class BagSummonHooks
    {
        [HarmonyPostfix, HarmonyPatch(typeof(PlayerController), nameof(PlayerController.Initialize))]
        private static void Attach(PlayerController __instance)
        {
            if (!(__instance is PlayerCharacter character)) return;
            var channel = BagSummonChannel.Get(character) ?? character.gameObject.AddComponent<BagSummonChannel>();
            channel.Initialize(character);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(PlayerController), nameof(PlayerController.OnConnected))]
        private static void Announce(PlayerController __instance, Player player) =>
            BagSummonChannel.Get(__instance)?.Announce(player);
    }
}
