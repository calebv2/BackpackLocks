using HarmonyLib;

namespace BackpackLocks;

[HarmonyPatch]
internal static class LockGrabHooks
{
	[HarmonyPrefix]
	[HarmonyPriority(800)]
	[HarmonyPatch(typeof(Interactor), "CheckHold")]
	private static bool Grab(Interactor __instance)
	{
		if (!ApplicationManager.IsHeadless)
		{
			return !LockVisual.TryGrab(__instance);
		}
		return true;
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(Interactor), "CheckRelease")]
	private static void Release(Interactor __instance)
	{
		LockVisual.ReleaseGrab(__instance);
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(Interactor), "AddOverlap")]
	private static bool AllowOverlapGrab(Interactor __instance)
	{
		return !LockVisual.IsGrabbingLock(__instance);
	}

	[HarmonyPrefix]
	[HarmonyPriority(800)]
	[HarmonyPatch(typeof(Interactor), "GetConfirmationOnInteractable")]
	private static bool CheckBeforeInventoryGrab(Interactor __instance)
	{
		if (!ApplicationManager.IsHeadless)
		{
			if (!LockVisual.IsGrabbingLock(__instance))
			{
				if (__instance.IsLocal && LockVisual.IsGrabPressed(__instance))
				{
					return !LockVisual.TryGrab(__instance);
				}
				return true;
			}
			return false;
		}
		return true;
	}

	[HarmonyPrefix]
	[HarmonyPriority(800)]
	[HarmonyPatch(typeof(Interactor), "StartInteract")]
	private static bool BlockInventoryDuringLockGrab(Interactor __instance, bool isFromNetwork)
	{
		if (!isFromNetwork)
		{
			return !LockVisual.IsGrabbingLock(__instance);
		}
		return true;
	}
}
