using System.Collections.Generic;
using System.Linq;
using Il2CppAlta.Character;
using Il2CppAlta.Inventory;

namespace BackpackLocks;

internal static class EquipmentLocks
{
	internal static bool CanWear(bool locked, int owner, int wearer)
	{
		if (locked)
		{
			if (owner > 0)
			{
				return wearer == owner;
			}
			return false;
		}
		return true;
	}

	internal static bool AllowsDock(Pickup bag, PickupDock dock)
	{
		if (bag == null || dock == null || !dock.IsOwnedByPlayer)
		{
			return true;
		}
		BagLock component = bag.GetComponent<BagLock>();
		if (!(component == null))
		{
			int wearer = BagLock.Account(dock.PlayerController?.NetworkPlayer);
			return CanWear(component.Locked, component.Owner, wearer) || AccessRules.StaffMayBypass(wearer);
		}
		return true;
	}

}
