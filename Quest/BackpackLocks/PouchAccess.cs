using System;
using Il2CppAlta.Carpentry;
using Il2CppAlta.Crafting;
using Il2CppAlta.Inventory;
using Il2CppAlta.Networking;
using Il2CppAlta.Networking.Scripts.Player;
using Il2CppAlta.Serialization;
using HarmonyLib;

namespace BackpackLocks;

[HarmonyPatch]
internal static class PouchAccess
{
	[HarmonyPrefix]
	[HarmonyPatch(typeof(DecraftingComponent), "TryDecraft")]
	private static bool CheckDecraft(DecraftingComponent __instance, ChiselingTool tool)
	{
		int account = BagLock.Account(tool?.RegisteredTool?.Pickup?.LastPlayerInteractor?.NetworkPlayer);
		return AccessRules.Allows(__instance.currentPart?.Entity, account);
	}

}
