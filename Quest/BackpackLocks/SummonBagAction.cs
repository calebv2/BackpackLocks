using HarmonyLib;

namespace BackpackLocks;

[HarmonyPatch]
internal static class SummonBagAction
{
	[HarmonyPrefix]
	[HarmonyPatch(typeof(UnityProfilerSessionQuickAccessAction), "get_IsValid")]
	private static bool IsValid(UnityProfilerSessionQuickAccessAction __instance, ref bool __result)
	{
		if (!SummonWheel.IsSummonAction(__instance))
			return true;

		__result = BagSummonChannel.Get(PlayerController.Current)?.CanRequest == true;
		return false;
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(UnityProfilerSessionQuickAccessAction), "get_IsIgnored")]
	private static bool IsIgnored(UnityProfilerSessionQuickAccessAction __instance, ref bool __result)
	{
		if (!SummonWheel.IsSummonAction(__instance))
			return true;

		__result = BagSummonChannel.Get(PlayerController.Current)?.IsAvailable != true;
		return false;
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(UnityProfilerSessionQuickAccessAction), "get_IsActive")]
	private static bool IsActive(UnityProfilerSessionQuickAccessAction __instance, ref bool __result)
	{
		if (!SummonWheel.IsSummonAction(__instance))
			return true;

		__result = false;
		return false;
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(UnityProfilerSessionQuickAccessAction), nameof(UnityProfilerSessionQuickAccessAction.Run))]
	private static bool Run(UnityProfilerSessionQuickAccessAction __instance, Controller __0)
	{
		if (!SummonWheel.IsSummonAction(__instance))
			return true;

		BagSummonChannel.Get(__0 != null ? __0.PlayerController : PlayerController.Current)?.Request();
		return false;
	}
}
