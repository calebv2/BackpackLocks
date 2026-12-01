using System;
using Il2CppAlta.Inventory;
using Il2CppAlta.Networking;
using HarmonyLib;

namespace BackpackLocks;

[HarmonyPatch]
internal static class BackpackHooks
{
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Pickup), "Initialize")]
	private static void Bind(Pickup __instance)
	{
		if (BagLock.IsBackpack(__instance))
		{
			(__instance.GetComponent<BagLock>() ?? __instance.gameObject.AddComponent<BagLock>()).Bind(__instance);
		}
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(Interactable), "CheckInteractAllowedAndReplace")]
	private static bool Check(Interactable __instance, Interactor interactor, ref bool __result)
	{
		if (interactor != null && !interactor.IsLocal)
			return true;
		if (AccessRules.AllowsInteraction(__instance, BagLock.Account(interactor)))
		{
			return true;
		}
		__result = false;
		return false;
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(PickupDock), "CheckAllowed", new Type[]
	{
		typeof(Interactor),
		typeof(Pickup),
		typeof(int),
		typeof(PickupDock)
	}, new ArgumentType[]
	{
		ArgumentType.Normal,
		ArgumentType.Normal,
		ArgumentType.Normal,
		ArgumentType.Out
	})]
	private static bool CheckDock(PickupDock __instance, Interactor interactor, Pickup pickup, ref PickupDock finalDock, ref PickupDock.AllowedResult __result)
	{
		if (interactor == null)
		{
			return true;
		}
		int account = BagLock.Account(interactor);
		if (EquipmentLocks.AllowsDock(pickup, __instance) && AccessRules.Allows(__instance.Entity, account) && AccessRules.Allows(pickup?.Entity, account))
		{
			return true;
		}
		finalDock = __instance;
		__result = PickupDock.AllowedResult.FilterFail;
		return false;
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(PickupContainer), "HandlePouchRequest")]
	private static bool CheckPouch(PickupContainer __instance, Controller controller)
	{
		int account = BagLock.Account(controller?.PlayerController?.NetworkPlayer);
		if (AccessRules.Allows(__instance.Entity, account))
		{
			return AccessRules.AllowsInteraction(__instance.dock, account);
		}
		return false;
	}
}
