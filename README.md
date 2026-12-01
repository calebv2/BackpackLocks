# Backpack Locks for A Township Tale

Download the DLL for your platform from [Releases](https://github.com/calebv2/BackpackLocks/releases). Install `BackpackLocks.dll` in the dedicated server's `Mods` folder and on MelonLoader PC clients. On LemonLoader Quest clients, rename `BackpackLocks.Quest.dll` to `BackpackLocks.dll` and replace the existing copy in `Mods`. Update and restart the dedicated server and clients for the v1.1.25 staff and trade deck changes.

- Equip an unclaimed backpack on your back or an unclaimed satchel on your belt to claim it. You can also hold an unclaimed bag and grab its padlock with your free hand. Claiming a bag locks it.
- Grab your bag's padlock to toggle it. You can do this while holding the bag, with the bag on the ground within reach, or with a satchel on your belt. When the server confirms a VR grab, the controller pulses and the padlock plays a sound. You can also press **L** while holding a bag. A closed red padlock is locked. An open blue padlock is unlocked.
- On the standard Bag, Hoarder Bag, and Satchel, the lock tracks the top row as the inventory bubbles shrink and expand. On the Ore, Barrel, and Timber Bags, the lock sits above the handle with about 25 cm of clearance in the bag's reference pose. On other bags, the lock follows the angle of the top inventory row.
- The owner can grab the locked bag and use its contents. Other players can use it while it is unlocked. Unlocking or lending a bag preserves its owner. Owner and lock state are stored with the bag in the server save.
- Server owners, moderators, and admins can handle locked bags and their contents. Their access leaves the saved owner and lock state alone. Servers without access to Alta's role lookup can set `StaffAccountIds` to a comma-separated list of account IDs in the dedicated server's `BackpackLocks` MelonPreferences category.
- A backpack purchased through a trade deck is delivered unlocked and belongs to the buyer. The normal lock rules still apply to stocked bags and failed purchases.
- Attached side pouches and items stored in them follow the bag's lock, including stack splitting and transfers to or from the pouch.
- A locked bag can only be equipped by its owner. When an existing locked bag loads on somebody else, the server takes it off and drops it nearby with its lock and contents intact.
- Removing the client DLL hides the lock and removes the mod's controls on that client. Keep the mod on the server to preserve and enforce each bag's saved lock for everyone.
- Select **Summon Backpack** on the VR quick-access wheel or press **B**. The server returns your closest dropped backpack within **18 meters** (about 60 feet). It equips the bag if your back slot is free. Otherwise it places the bag within reach if there is space. The bag keeps its items and lock state. Bags held by players or stored in docks stay where they are.

The release DLL includes the original Quest Summon Backpack icon and uses it by default on the PC quick-access wheel.

## Building

Install Unity 2020.3.23f1 and point the build script at a local PC install of A Township Tale with MelonLoader. Pass `-UnityEditor` if Unity is installed outside the standard Unity Hub location.

```powershell
.\Build.ps1 -GamePath 'D:\Games\A Township Tale'
```

The build writes `BackpackLocks.dll` in the repository directory. To embed the Quest icon when building from source, pass `-QuestIconMesh` with the path to the mesh or place `QuestSummonIcon.mesh` in the game's `UserData/BackpackLocks` folder before building. Source builds without the mesh use the standard PC icon as a fallback.

The Quest client uses the same dedicated server. Build `Quest/BackpackLocks.csproj` with .NET 8, setting `QuestReferences` to the directory containing the Quest IL2CPP and LemonLoader reference DLLs. Set `QuestIconMesh` to embed the same icon mesh.
