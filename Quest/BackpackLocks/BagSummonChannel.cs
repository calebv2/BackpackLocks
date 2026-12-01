using System;
using Il2CppAlta.Character;
using Il2CppAlta.Networking;
using Il2CppAlta.Networking.Scripts.Player;
using Il2CppAlta.Serialization;
using UnityEngine;

namespace BackpackLocks;

internal sealed class BagSummonChannel : MonoBehaviour
{
	private const EntityMessageType Message = (EntityMessageType)240;
	private const EntityMessageType StaffMessage = (EntityMessageType)241;
	private PlayerCharacter character;
	private bool serverReady;

	public BagSummonChannel(IntPtr pointer) : base(pointer) { }

	internal bool IsAvailable => serverReady;
	internal bool StaffAllowed { get; private set; }
	internal bool CanRequest => serverReady && character != null && character.IsAlive && !character.IsDowned && !character.IsSpirit;

	internal static BagSummonChannel Get(PlayerController player) => player?.GetComponent<BagSummonChannel>();

	internal void Initialize(PlayerCharacter player)
	{
		if (character != null)
			return;

		character = player;
		character.Entity.MessageHandler.SetHandler(Message, (Action<IPlayer, Stream>)Receive);
		character.Entity.MessageHandler.SetHandler(StaffMessage, (Action<IPlayer, Stream>)ReceiveStaff);
	}

	private void ReceiveStaff(IPlayer sender, Stream stream)
	{
		if (!stream.IsReadingOnRemoteClient() || !character.IsLocalPlayer)
			return;
		bool allowed = false;
		stream.SerializeBool(ref allowed);
		StaffAllowed = allowed;
	}

	internal void Request()
	{
		if (!CanRequest || !character.IsLocalPlayer)
			return;

		InternalMessage.SendToServer(character.Entity.Cast<INetworkEntity>(), Message,
			(Action<IPlayer, Stream>)((_, _) => { }), NetworkEntity.SyncChannel);
	}

	private void Receive(IPlayer sender, Stream stream)
	{
		if (!stream.IsReadingOnRemoteClient())
			return;

		int value = 0;
		stream.SerializeInteger(ref value, 0, 3);
		serverReady = true;
		if (!character.IsLocalPlayer)
			return;

		switch ((SummonResult)value)
		{
			case SummonResult.Returned:
				character.MessageDisplay?.Display("Backpack summoned.");
				break;
			case SummonResult.Unavailable:
				character.MessageDisplay?.Display("No dropped backpack of yours within 18 m.");
				break;
			case SummonResult.Obstructed:
				character.MessageDisplay?.Display("Make space nearby to summon your backpack.");
				break;
		}
	}
}
