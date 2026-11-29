using CampusBook.Entities;
using CampusBook.Facade.Common;
using CampusBook.Facade.ViewModels.Admin;

namespace CampusBook.Facade.Interface;

public interface IPermissionService
{
    Task<bool> HasPermissionAsync(int userId, string permissionName);
    Task<IReadOnlySet<string>> GetUserPermissionsAsync(int userId);
    void InvalidateUserPermissionsCache(int userId);
    void InvalidateAllPermissionsCache();
    Task<ServiceResult> AssignGroupToUserAsync(int userId, string groupName);
    Task<ServiceResult> RemoveGroupFromUserAsync(int userId, string groupName);
    Task<ServiceResult> GrantDirectPermissionAsync(int userId, string permissionName);
    Task<ServiceResult> RevokeDirectPermissionAsync(int userId, string permissionName);
    Task<IEnumerable<PermissionGroup>> GetGroupsAsync();
    Task<IEnumerable<PermissionGroup>> GetGroupsWithPermissionsAsync();
    Task<PermissionGroup?> GetGroupByIdAsync(int groupId);
    Task<IEnumerable<Permission>> GetAllPermissionsAsync();

    // Role / Group CRUD & Checkbox Access Management
    Task<ServiceResult<PermissionGroup>> CreateRoleAsync(string groupName, string? description, IEnumerable<int> permissionIds);
    Task<ServiceResult> UpdateRoleAsync(int groupId, string groupName, string? description, IEnumerable<int> permissionIds);
    Task<ServiceResult> DeleteRoleAsync(int groupId);
    Task<PermissionManagementViewModel> GetPermissionManagementViewModelAsync();
    Task<UserAccessEditViewModel?> GetUserAccessForEditAsync(int userId);
    Task<ServiceResult<User>> SaveUserAccessByEmailAsync(string email, IEnumerable<int> groupIds, IEnumerable<int> permissionIds);
    Task<ServiceResult> SaveUserAccessByIdAsync(int userId, IEnumerable<int> groupIds, IEnumerable<int> permissionIds);
}
