using CampusBook.DataAccess.Interface;
using CampusBook.Entities;
using CampusBook.Facade.Common;
using CampusBook.Facade.Interface;
using CampusBook.Facade.ViewModels.Admin;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace CampusBook.Facade.Implementation;

public class PermissionService : IPermissionService
{
    private readonly IPermissionRepository _permissionRepository;
    private readonly IMemoryCache _memoryCache;
    private readonly ILogger<PermissionService> _logger;

    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(2);
    private const string CacheKeyPrefix = "UserPermissions_";
    private static long _cacheVersion = 1;

    public PermissionService(
        IPermissionRepository permissionRepository,
        IMemoryCache memoryCache,
        ILogger<PermissionService> logger)
    {
        _permissionRepository = permissionRepository;
        _memoryCache = memoryCache;
        _logger = logger;
    }

    private static string BuildCacheKey(int userId) => $"{CacheKeyPrefix}{Interlocked.Read(ref _cacheVersion)}_{userId}";

    public async Task<bool> HasPermissionAsync(int userId, string permissionName)
    {
        if (userId <= 0 || string.IsNullOrWhiteSpace(permissionName))
        {
            return false;
        }

        var permissions = await GetUserPermissionsAsync(userId);
        return permissions.Contains(permissionName);
    }

    public async Task<IReadOnlySet<string>> GetUserPermissionsAsync(int userId)
    {
        if (userId <= 0)
        {
            return new HashSet<string>();
        }

        var cacheKey = BuildCacheKey(userId);
        if (_memoryCache.TryGetValue(cacheKey, out IReadOnlySet<string>? cached) && cached != null)
        {
            return cached;
        }

        var permissions = await _permissionRepository.GetUserEffectivePermissionsAsync(userId);

        var cacheOptions = new MemoryCacheEntryOptions
        {
            SlidingExpiration = CacheDuration,
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
        };

        _memoryCache.Set(cacheKey, permissions, cacheOptions);
        return permissions;
    }

    public void InvalidateUserPermissionsCache(int userId)
    {
        if (userId > 0)
        {
            var cacheKey = BuildCacheKey(userId);
            _memoryCache.Remove(cacheKey);
            _logger.LogInformation("Invalidated permission cache for User {UserId}", userId);
        }
    }

    public void InvalidateAllPermissionsCache()
    {
        Interlocked.Increment(ref _cacheVersion);
        _logger.LogInformation("Global permission cache invalidated (version incremented)");
    }

    public async Task<ServiceResult> AssignGroupToUserAsync(int userId, string groupName)
    {
        if (userId <= 0) return ServiceResult.Fail("Invalid user identifier.");

        var group = await _permissionRepository.GetGroupByNameAsync(groupName);
        if (group == null)
        {
            return ServiceResult.Fail($"Permission group '{groupName}' not found.");
        }

        await _permissionRepository.AssignUserToGroupAsync(userId, group.PermissionGroupId);
        InvalidateUserPermissionsCache(userId);

        _logger.LogInformation("Assigned group {GroupName} to User {UserId}", groupName, userId);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> RemoveGroupFromUserAsync(int userId, string groupName)
    {
        if (userId <= 0) return ServiceResult.Fail("Invalid user identifier.");

        var group = await _permissionRepository.GetGroupByNameAsync(groupName);
        if (group == null)
        {
            return ServiceResult.Fail($"Permission group '{groupName}' not found.");
        }

        await _permissionRepository.RemoveUserFromGroupAsync(userId, group.PermissionGroupId);
        InvalidateUserPermissionsCache(userId);

        _logger.LogInformation("Removed group {GroupName} from User {UserId}", groupName, userId);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> GrantDirectPermissionAsync(int userId, string permissionName)
    {
        if (userId <= 0) return ServiceResult.Fail("Invalid user identifier.");

        var permissions = await _permissionRepository.GetAllPermissionsAsync();
        var permission = permissions.FirstOrDefault(p => string.Equals(p.Name, permissionName, StringComparison.OrdinalIgnoreCase));
        if (permission == null)
        {
            return ServiceResult.Fail($"Permission '{permissionName}' not found.");
        }

        await _permissionRepository.SetUserDirectPermissionAsync(userId, permission.PermissionId, true);
        InvalidateUserPermissionsCache(userId);

        _logger.LogInformation("Granted direct permission {PermissionName} to User {UserId}", permissionName, userId);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> RevokeDirectPermissionAsync(int userId, string permissionName)
    {
        if (userId <= 0) return ServiceResult.Fail("Invalid user identifier.");

        var permissions = await _permissionRepository.GetAllPermissionsAsync();
        var permission = permissions.FirstOrDefault(p => string.Equals(p.Name, permissionName, StringComparison.OrdinalIgnoreCase));
        if (permission == null)
        {
            return ServiceResult.Fail($"Permission '{permissionName}' not found.");
        }

        // Setting IsGranted = false creates an explicit deny that overrides any group grants
        await _permissionRepository.SetUserDirectPermissionAsync(userId, permission.PermissionId, false);
        InvalidateUserPermissionsCache(userId);

        _logger.LogInformation("Explicitly revoked permission {PermissionName} from User {UserId}", permissionName, userId);
        return ServiceResult.Ok();
    }

    public async Task<IEnumerable<PermissionGroup>> GetGroupsAsync()
    {
        return await _permissionRepository.GetAllGroupsAsync();
    }

    public async Task<IEnumerable<PermissionGroup>> GetGroupsWithPermissionsAsync()
    {
        return await _permissionRepository.GetAllGroupsWithPermissionsAsync();
    }

    public async Task<PermissionGroup?> GetGroupByIdAsync(int groupId)
    {
        return await _permissionRepository.GetGroupByIdAsync(groupId);
    }

    public async Task<IEnumerable<Permission>> GetAllPermissionsAsync()
    {
        return await _permissionRepository.GetAllPermissionsAsync();
    }

    public async Task<ServiceResult<PermissionGroup>> CreateRoleAsync(string groupName, string? description, IEnumerable<int> permissionIds)
    {
        if (string.IsNullOrWhiteSpace(groupName))
        {
            return ServiceResult<PermissionGroup>.Fail("Role name is required.");
        }

        var trimmedName = groupName.Trim();
        var existing = await _permissionRepository.GetGroupByNameAsync(trimmedName);
        if (existing != null)
        {
            return ServiceResult<PermissionGroup>.Fail($"A role named '{trimmedName}' already exists.");
        }

        var created = await _permissionRepository.CreateGroupAsync(trimmedName, description, permissionIds ?? Enumerable.Empty<int>());
        InvalidateAllPermissionsCache();
        _logger.LogInformation("Created new role '{RoleName}' (ID: {RoleId})", created.GroupName, created.PermissionGroupId);

        return ServiceResult<PermissionGroup>.Ok(created);
    }

    public async Task<ServiceResult> UpdateRoleAsync(int groupId, string groupName, string? description, IEnumerable<int> permissionIds)
    {
        if (groupId <= 0) return ServiceResult.Fail("Invalid role identifier.");
        if (string.IsNullOrWhiteSpace(groupName)) return ServiceResult.Fail("Role name is required.");

        var group = await _permissionRepository.GetGroupByIdAsync(groupId);
        if (group == null) return ServiceResult.Fail("Role not found.");

        var trimmedName = groupName.Trim();
        if (!group.IsSystem)
        {
            var duplicate = await _permissionRepository.GetGroupByNameAsync(trimmedName);
            if (duplicate != null && duplicate.PermissionGroupId != groupId)
            {
                return ServiceResult.Fail($"Another role named '{trimmedName}' already exists.");
            }
        }

        var updated = await _permissionRepository.UpdateGroupAsync(groupId, trimmedName, description, permissionIds ?? Enumerable.Empty<int>());
        if (!updated) return ServiceResult.Fail("Could not update role.");

        InvalidateAllPermissionsCache();
        _logger.LogInformation("Updated role '{RoleName}' (ID: {RoleId})", trimmedName, groupId);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> DeleteRoleAsync(int groupId)
    {
        var group = await _permissionRepository.GetGroupByIdAsync(groupId);
        if (group == null) return ServiceResult.Fail("Role not found.");
        if (group.IsSystem) return ServiceResult.Fail("Built-in system roles cannot be deleted.");

        var deleted = await _permissionRepository.DeleteGroupAsync(groupId);
        if (!deleted) return ServiceResult.Fail("Could not delete role.");

        InvalidateAllPermissionsCache();
        _logger.LogInformation("Deleted custom role '{RoleName}' (ID: {RoleId})", group.GroupName, groupId);
        return ServiceResult.Ok();
    }

    public async Task<PermissionManagementViewModel> GetPermissionManagementViewModelAsync()
    {
        var groups = (await _permissionRepository.GetAllGroupsWithPermissionsAsync()).ToList();
        var permissions = (await _permissionRepository.GetAllPermissionsAsync()).ToList();
        var users = (await _permissionRepository.GetAllUsersWithPermissionsAsync()).ToList();

        var permById = permissions.ToDictionary(p => p.PermissionId, p => p.Name);
        var groupPermsById = groups.ToDictionary(
            g => g.PermissionGroupId,
            g => g.GroupMaps.Select(gm => gm.PermissionId).ToHashSet());

        var userSummaries = new List<UserAccessSummaryItem>();
        foreach (var u in users)
        {
            var explicitGroupIds = u.UserPermissions
                .Where(up => up.PermissionGroupId.HasValue)
                .Select(up => up.PermissionGroupId!.Value)
                .Distinct()
                .ToList();

            var effectiveGroupIds = new HashSet<int>(explicitGroupIds);
            if (u.RoleId > 0) effectiveGroupIds.Add(u.RoleId);

            var effectivePermIds = new HashSet<int>();
            foreach (var gid in effectiveGroupIds)
            {
                if (groupPermsById.TryGetValue(gid, out var gPerms))
                {
                    foreach (var pid in gPerms) effectivePermIds.Add(pid);
                }
            }

            int directGrants = 0;
            int directRevokes = 0;
            foreach (var up in u.UserPermissions.Where(x => x.PermissionId.HasValue))
            {
                if (up.IsGranted)
                {
                    effectivePermIds.Add(up.PermissionId!.Value);
                    directGrants++;
                }
                else
                {
                    effectivePermIds.Remove(up.PermissionId!.Value);
                    directRevokes++;
                }
            }

            var assignedGroupNames = groups
                .Where(g => effectiveGroupIds.Contains(g.PermissionGroupId))
                .Select(g => g.GroupName)
                .ToList();

            var effectivePermNames = effectivePermIds
                .Where(pid => permById.ContainsKey(pid))
                .Select(pid => permById[pid])
                .OrderBy(n => n)
                .ToList();

            userSummaries.Add(new UserAccessSummaryItem
            {
                UserId = u.UserId,
                FullName = u.FullName,
                Email = u.Email,
                StudentId = u.StudentId,
                BaseRole = u.Role?.RoleName ?? "Student",
                IsActive = u.IsActive,
                AssignedGroups = assignedGroupNames,
                EffectivePermissions = effectivePermNames,
                DirectGrantCount = directGrants,
                DirectRevokeCount = directRevokes
            });
        }

        return new PermissionManagementViewModel
        {
            Groups = groups,
            Permissions = permissions,
            PermissionsByModule = permissions
                .GroupBy(p => p.Module)
                .OrderBy(g => g.Key)
                .ToDictionary(g => g.Key, g => g.OrderBy(p => p.Name).ToList()),
            UserAccessList = userSummaries,
            AllUserEmails = users.Select(u => u.Email).OrderBy(e => e).ToList()
        };
    }

    public async Task<UserAccessEditViewModel?> GetUserAccessForEditAsync(int userId)
    {
        var user = await _permissionRepository.GetUserByIdWithPermissionsAsync(userId);
        if (user == null) return null;

        var groups = (await _permissionRepository.GetAllGroupsWithPermissionsAsync()).ToList();
        var permissions = (await _permissionRepository.GetAllPermissionsAsync()).ToList();
        var effectiveNames = await _permissionRepository.GetUserEffectivePermissionsAsync(userId);

        var selectedGroupIds = user.UserPermissions
            .Where(up => up.PermissionGroupId.HasValue)
            .Select(up => up.PermissionGroupId!.Value)
            .Distinct()
            .ToList();

        var selectedPermIds = permissions
            .Where(p => effectiveNames.Contains(p.Name))
            .Select(p => p.PermissionId)
            .ToList();

        return new UserAccessEditViewModel
        {
            UserId = user.UserId,
            FullName = user.FullName,
            Email = user.Email,
            StudentId = user.StudentId,
            BaseRole = user.Role?.RoleName ?? "Student",
            SelectedGroupIds = selectedGroupIds,
            SelectedPermissionIds = selectedPermIds,
            AllGroups = groups,
            PermissionsByModule = permissions
                .GroupBy(p => p.Module)
                .OrderBy(g => g.Key)
                .ToDictionary(g => g.Key, g => g.OrderBy(p => p.Name).ToList())
        };
    }

    public async Task<ServiceResult<User>> SaveUserAccessByEmailAsync(string email, IEnumerable<int> groupIds, IEnumerable<int> permissionIds)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return ServiceResult<User>.Fail("User email address is required.");
        }

        var user = await _permissionRepository.GetUserByEmailWithPermissionsAsync(email);
        if (user == null)
        {
            return ServiceResult<User>.Fail($"No user found with email '{email.Trim()}'.");
        }

        await _permissionRepository.SyncUserAccessAsync(user.UserId, groupIds ?? Enumerable.Empty<int>(), permissionIds ?? Enumerable.Empty<int>());
        InvalidateUserPermissionsCache(user.UserId);
        _logger.LogInformation("Updated access permissions for user {Email} (ID: {UserId})", user.Email, user.UserId);

        return ServiceResult<User>.Ok(user);
    }

    public async Task<ServiceResult> SaveUserAccessByIdAsync(int userId, IEnumerable<int> groupIds, IEnumerable<int> permissionIds)
    {
        var user = await _permissionRepository.GetUserByIdWithPermissionsAsync(userId);
        if (user == null)
        {
            return ServiceResult.Fail("User not found.");
        }

        await _permissionRepository.SyncUserAccessAsync(userId, groupIds ?? Enumerable.Empty<int>(), permissionIds ?? Enumerable.Empty<int>());
        InvalidateUserPermissionsCache(userId);
        _logger.LogInformation("Updated access permissions for user {Email} (ID: {UserId})", user.Email, userId);

        return ServiceResult.Ok();
    }
}
