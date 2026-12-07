using System;
using System.Linq;
using System.Threading.Tasks;
using Alta.Api.DataTransferModels.Models.Responses;
using Alta.Networking.Servers;
using MelonLoader;

namespace BackpackLocks
{
    internal static class StaffAccess
    {
        private static MelonPreferences_Entry<string> localStaff;

        internal static void Initialize() => localStaff = MelonPreferences.CreateCategory("BackpackLocks")
            .CreateEntry("StaffAccountIds", "", description: "Comma-separated staff account IDs for servers without Alta role lookup.");

        internal static bool CanBypass(int account)
        {
            if (account <= 0) return false;
            if (NetworkSceneManager.IsServer)
            {
                Player player = Player.GetPlayer(account);
                return BagSummonChannel.Get(player?.PlayerController)?.ServerStaffAllowed(account) == true;
            }
            PlayerController local = PlayerController.Current;
            return BagLock.Account(local?.NetworkPlayer) == account && BagSummonChannel.Get(local)?.ClientStaffAllowed == true;
        }

        internal static bool IsConfiguredStaff(int account) => !string.IsNullOrWhiteSpace(localStaff?.Value) &&
            localStaff.Value.Split(',').Any(value => int.TryParse(value.Trim(), out int id) && id == account);

        internal static async Task<bool> FetchRole(int account)
        {
            try
            {
                var server = ServerHandler.Current?.ServerInfo;
                if (server == null) return false;
                if (server.OwnerType == ServerOwnerType.Individual && server.OwnerIdentifier == account) return true;
                // The same permission the game uses for server console access.
                try
                {
                    if (await ApiAccess.ApiClient.ServerClient.HasPermissionsInServer(server.Identifier, account,
                        new[] { GroupPermissions.Console })) return true;
                }
                catch (Exception)
                {
                    // Fall through to the group role check.
                }
                int group = server.GroupIdentifier ?? (server.OwnerType == ServerOwnerType.Group ? server.OwnerIdentifier : 0);
                if (group <= 0) return false;
                var api = ApiAccess.ApiClient.LowLevel;
                GroupMemberInfo member = await api.GetGroupMemberInfo(group, account);
                if (member == null || member.UserIdentifier != account || member.GroupIdentifier != group) return false;
                if (IsStaffRole(member.RoleIdentifier, null)) return true;
                if (member.RoleIdentifier <= (int)GroupRoleIdentifier.Member) return false;
                GroupInfoDetailed info = await api.GetGroupByIdentifier(group);
                return IsStaffRole(member.RoleIdentifier, info?.Roles?.FirstOrDefault(role => role.Identifier == member.RoleIdentifier)?.Name);
            }
            catch (Exception)
            {
                // Role lookup may be unavailable on a self-hosted server. Fail closed.
                return false;
            }
        }

        internal static bool IsStaffRole(int role, string name) =>
            role == (int)GroupRoleIdentifier.Moderator || role == (int)GroupRoleIdentifier.Owner ||
            string.Equals(name, "Admin", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(name, "Administrator", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(name, "Moderator", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(name, "Owner", StringComparison.OrdinalIgnoreCase);
    }
}
