using Il2CppAlta.Crafting;
using Il2CppAlta.Inventory;
using Il2CppAlta.Networking;

namespace BackpackLocks;

internal static class AccessRules
{
	internal static bool StaffMayBypass(int account)
	{
		PlayerController local = PlayerController.Current;
		return account > 0 && BagLock.Account(local?.NetworkPlayer) == account &&
			BagSummonChannel.Get(local)?.StaffAllowed == true;
	}

	internal static bool Allows(NetworkEntity entity, int account)
	{
		int num = 0;
		while (entity != null && num < 24)
		{
			NetworkEntity networkEntity = ((entity.PrefabRoot != null) ? entity.PrefabRoot : entity);
			BagLock component = networkEntity.GetComponent<BagLock>();
			if (component != null && component.Locked && account != component.Owner && !StaffMayBypass(account))
			{
				return false;
			}
			entity = (networkEntity.CommonPickup?.CraftingPart ?? networkEntity.GetComponent<CraftingPart>())?.ConnectedTo?.Entity ?? networkEntity.CommonPickup?.Dock?.Entity ?? (networkEntity.IsInitialized ? networkEntity.ChunkingParent : null);
			num++;
		}
		return entity == null;
	}

	internal static bool AllowsInteraction(Interactable target, int account)
	{
		if (target == null)
		{
			return true;
		}
		if (Allows(target.Entity, account))
		{
			var pickupDock = target.TryCast<PickupDock>();
			if (pickupDock != null && pickupDock.DockedPickup != null)
			{
				return Allows(pickupDock.DockedPickup.Entity, account);
			}
			return true;
		}
		return false;
	}
}
