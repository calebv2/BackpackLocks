using System.Collections.Generic;
using System.Linq;
using Alta.Character;
using Alta.Inventory;

namespace BackpackLocks
{
    internal static class EquipmentLocks
    {
        private static readonly HashSet<BagLock> PendingRelease = new HashSet<BagLock>();

        internal static bool CanWear(bool locked, int owner, int wearer) =>
            !locked || (owner > 0 && wearer == owner) || StaffAccess.CanBypass(wearer);

        private const uint WoodenNetHash = 53540u;

        internal static bool AllowsDock(Pickup bag, PickupDock dock)
        {
            if (bag == null || dock == null) return true;
            var state = bag.GetComponent<BagLock>();
            if (state == null) return true;
            // A locked bag caught in a net could not be taken back out. Keep it out of nets.
            if (state.Locked && IsNet(dock)) return false;
            if (!dock.IsOwnedByPlayer) return true;
            return CanWear(state.Locked, state.Owner, BagLock.Account(dock.PlayerController?.NetworkPlayer));
        }

        internal static bool IsNet(PickupDock dock)
        {
            var entity = dock.Entity;
            var root = entity != null && entity.PrefabRoot != null ? entity.PrefabRoot : entity;
            if (root == null) return false;
            return (root.Prefab != null && root.Prefab.Hash == WoodenNetHash) ||
                root.name.StartsWith("Wooden Net", System.StringComparison.Ordinal);
        }

        internal static void CheckExisting(BagLock state, PlayerCharacter wearer)
        {
            int account = BagLock.Account(wearer.NetworkPlayer);
            if (account > 0 && !CanWear(state.Locked, state.Owner, account)) PendingRelease.Add(state);
        }

        // A locked bag that still ends up in a net (a save from an older version, or a
        // dock made without a hand) is dropped out of it on the next frame.
        internal static void CheckNet(BagLock state, PickupDock dock)
        {
            if (state.Locked && dock != null && state.Bag != null && state.Bag.Dock == dock && IsNet(dock))
                PendingRelease.Add(state);
        }

        internal static void Untrack(BagLock state) => PendingRelease.Remove(state);

        internal static void ReleaseForeignBags()
        {
            if (PendingRelease.Count == 0) return;
            var pending = PendingRelease.ToArray();
            PendingRelease.Clear();
            foreach (BagLock state in pending)
            {
                Pickup bag = state != null ? state.Bag : null;
                if (bag == null || bag.Entity == null || bag.Entity.IsBeingDestroyed || bag.Dock == null) continue;
                PlayerCharacter wearer = null;
                if (!state.Locked || !IsNet(bag.Dock))
                {
                    if (!bag.Dock.IsOwnedByPlayer || !(bag.Dock.PlayerController is PlayerCharacter owner)) continue;
                    wearer = owner;
                    int account = BagLock.Account(wearer.NetworkPlayer);
                    if (account <= 0 || CanWear(state.Locked, state.Owner, account)) continue;
                }
                if (!bag.Entity.IsInitialized || !bag.Entity.IsSendingMessages)
                {
                    PendingRelease.Add(state);
                    continue;
                }

                // Wait until the docking callback has finished before changing the dock.
                bag.Undock(null, isScalingBack: true, 1);
                if (wearer == null)
                {
                    BackpackLocksMod.Log.Msg($"BACKPACK_NET_RELEASE bag={bag.Entity.Identifier} owner={state.Owner}");
                    bag.Entity.ForcePositionSync();
                }
                else if (bag.Rigidbody == null || wearer.Head == null || !BagSummon.TryPlaceNear(bag, wearer))
                    bag.Entity.ForcePositionSync();
            }
        }
    }
}
