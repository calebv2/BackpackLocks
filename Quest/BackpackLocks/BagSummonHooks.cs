using Il2CppAlta.Character;
using HarmonyLib;

namespace BackpackLocks;

[HarmonyPatch]
internal static class BagSummonHooks
{
	[HarmonyPostfix]
	[HarmonyPatch(typeof(PlayerController), "Initialize")]
	private static void Attach(PlayerController __instance)
	{
		var playerCharacter = __instance.TryCast<PlayerCharacter>();
		if (playerCharacter != null)
		{
			(BagSummonChannel.Get(playerCharacter) ?? playerCharacter.gameObject.AddComponent<BagSummonChannel>()).Initialize(playerCharacter);
		}
	}

}
