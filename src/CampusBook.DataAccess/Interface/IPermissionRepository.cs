using CampusBook.Entities;

namespace CampusBook.DataAccess.Interface;

public interface IPermissionRepository : IRepository<Permission>
{
    Task<bool> HasPermissionAsync(int userId, string permissionName);
    Task<IReadOnlySet<string>> GetUserEffectivePermissionsAsync(int userId);
    Task<PermissionGroup?> GetGroupByNameAsync(string groupName);
    Task<PermissionGroup?> GetGroupByIdAsync(int groupId);
    Task<IEnumerable<PermissionGroup>> GetAllGroupsAsync();
    Task<IEnumerable<PermissionGroup>> GetAllGroupsWithPermissionsAsync();
    Task<PermissionGroup> CreateGroupAsync(string groupName, string? description, IEnumerable<int> permissionIds);
    Task<bool> UpdateGroupAsync(int groupId, string groupName, string? description, IEnumerable<int> permissionIds);
    Task<bool> DeleteGroupAsync(int groupId);
    Task<IEnumerable<Permission>> GetAllPermissionsAsync();
    Task<IEnumerable<PermissionGroupMap>> GetGroupMapsAsync(int groupId);
    Task<User?> GetUserByEmailWithPermissionsAsync(string email);
    Task<User?> GetUserByIdWithPermissionsAsync(int userId);
    Task<IEnumerable<User>> GetAllUsersWithPermissionsAsync();
    Task SyncUserAccessAsync(int userId, IEnumerable<int> selectedGroupIds, IEnumerable<int> selectedPermissionIds);
    Task AssignUserToGroupAsync(int userId, int groupId);
    Task RemoveUserFromGroupAsync(int userId, int groupId);
    Task SetUserDirectPermissionAsync(int userId, int permissionId, bool isGranted);
    Task RemoveUserDirectPermissionAsync(int userId, int permissionId);
}
