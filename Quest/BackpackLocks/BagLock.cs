using System;
using Il2CppAlta.Character;
using Il2CppAlta.Inventory;
using Il2CppAlta.Networking;
using Il2CppAlta.Networking.Scripts.Player;
using Il2CppAlta.Serialization;
using UnityEngine;

namespace BackpackLocks;

public sealed class BagLock : MonoBehaviour
{
	private const EntityMessageType Message = (EntityMessageType)239;

	private Pickup bag;
	private LockVisual visual;
	private static Il2CppSystem.Predicate<PickupTag> bagTag;

	internal int Owner { get; private set; }
	internal bool Locked { get; private set; }
	internal bool Ready { get; private set; }

	public BagLock(IntPtr pointer) : base(pointer) { }

	internal static bool IsSatchel(Pickup pickup)
	{
		var item = pickup?.Item;
		return item != null && item.Hash == 52401 && item.name == "Satchel";
	}

	internal static bool IsBackpack(Pickup pickup)
	{
		var item = pickup?.Item;
		if (item == null)
			return false;
		if (IsSatchel(pickup) || (item.Hash == 19888 && item.name == "Modular Bag (Obsolete)"))
			return true;
		bagTag ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Predicate<PickupTag>>(
			(Predicate<PickupTag>)(tag => tag != null && tag.name == "Bag"));
		return item.Tags != null && item.Tags.Exists(bagTag);
	}

	internal static bool IsWornSatchel(Pickup pickup, PlayerController owner)
	{
		var character = owner?.TryCast<PlayerCharacter>();
		var dock = pickup?.Dock;
		return IsSatchel(pickup) && character != null && dock != null && dock.PlayerController == owner &&
			character.BeltDocks?.Components?.Contains(dock) == true;
	}

	internal static int Account(Player player) => player?.UserInfo?.Identifier ?? 0;

	internal static int Account(Interactor hand) => Account(hand?.Controller?.PlayerController?.NetworkPlayer);

	internal void Bind(Pickup pickup)
	{
		if (bag != null)
			return;

		bag = pickup;
		bag.Entity.MessageHandler.SetHandler(Message, (Action<IPlayer, Stream>)ReceiveState);
		visual = new LockVisual(bag, this);
	}

	internal void Request(bool locked, PlayerController player)
	{
		InternalMessage.SendToServer(bag.Entity.Cast<INetworkEntity>(), Message, (Action<IPlayer, Stream>)((_, stream) =>
		{
			var requested = locked;
			stream.SerializeBool(ref requested);
		}), NetworkEntity.SyncChannel);
	}

	private void ReceiveState(IPlayer sender, Stream stream)
	{
		if (!stream.IsReadingOnRemoteClient())
			return;

		int owner = 0;
		bool locked = false;
		stream.SerializeInteger(ref owner);
		stream.SerializeBool(ref locked);
		Owner = owner;
		Locked = locked;
		Ready = true;
	}

	private void LateUpdate() => visual?.Update();

	private void OnDestroy() => visual?.Remove();
}
