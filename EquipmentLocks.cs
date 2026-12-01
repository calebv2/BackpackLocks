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

        internal static bool AllowsDock(Pickup bag, PickupDock dock)
        {
            if (bag == null || dock == null || !dock.IsOwnedByPlayer) return true;
            var state = bag.GetComponent<BagLock>();
            return state == null || CanWear(state.Locked, state.Owner, BagLock.Account(dock.PlayerController?.NetworkPlayer));
        }

        internal static void CheckExisting(BagLock state, PlayerCharacter wearer)
        {
            int account = BagLock.Account(wearer.NetworkPlayer);
            if (account > 0 && !CanWear(state.Locked, state.Owner, account)) PendingRelease.Add(state);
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
                if (bag == null || bag.Entity == null || bag.Entity.IsBeingDestroyed || bag.Dock == null || !bag.Dock.IsOwnedByPlayer ||
                    !(bag.Dock.PlayerController is PlayerCharacter wearer)) continue;
                int account = BagLock.Account(wearer.NetworkPlayer);
                if (account <= 0 || CanWear(state.Locked, state.Owner, account)) continue;
                if (!bag.Entity.IsInitialized || !bag.Entity.IsSendingMessages)
                {
                    PendingRelease.Add(state);
                    continue;
                }

                // Wait until the docking callback has finished before changing the dock.
                bag.Undock(null, isScalingBack: true, 1);
                if (bag.Rigidbody == null || wearer.Head == null || !BagSummon.TryPlaceNear(bag, wearer))
                    bag.Entity.ForcePositionSync();
            }
        }
    }
}
