using System;
using MelonLoader;
using UnityEngine.InputSystem;
using Il2CppInterop.Runtime.Injection;

namespace BackpackLocks;

public sealed class BackpackLocksMod : MelonMod
{
	internal static MelonLogger.Instance Log;

	public override void OnInitializeMelon()
	{
		Log = LoggerInstance;
		try
		{
			ClassInjector.RegisterTypeInIl2Cpp<BagLock>();
			ClassInjector.RegisterTypeInIl2Cpp<BagSummonChannel>();
			Log.Msg("Backpack Locks enabled.");
		}
		catch (Exception ex)
		{
			HarmonyInstance.UnpatchSelf();
			Log.Error("Backpack Locks could not start: " + ex);
		}
	}

	public override void OnUpdate()
	{
		if (ApplicationManager.IsHeadless)
		{
			return;
		}
		LockVisual.ClearReleasedGrabs();
		BagSummonChannel bagSummonChannel = BagSummonChannel.Get(PlayerController.Current);
		if ((object)bagSummonChannel != null)
		{
			Keyboard current = Keyboard.current;
			if (current != null && current.bKey.wasPressedThisFrame)
			{
				bagSummonChannel.Request();
			}
		}
	}
}
