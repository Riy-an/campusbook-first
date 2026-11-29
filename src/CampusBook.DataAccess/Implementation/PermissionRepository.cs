using CampusBook.DataAccess.Interface;
using CampusBook.Entities;
using Microsoft.EntityFrameworkCore;

namespace CampusBook.DataAccess.Implementation;

public class PermissionRepository : Repository<Permission>, IPermissionRepository
{
    public PermissionRepository(ApplicationDbContext context) : base(context)
    {
    }

    public async Task<bool> HasPermissionAsync(int userId, string permissionName)
    {
        if (userId <= 0 || string.IsNullOrWhiteSpace(permissionName))
        {
            return false;
        }

        var permissions = await GetUserEffectivePermissionsAsync(userId);
        return permissions.Contains(permissionName);
    }

    public async Task<IReadOnlySet<string>> GetUserEffectivePermissionsAsync(int userId)
    {
        if (userId <= 0)
        {
            return new HashSet<string>();
        }

        // Check user existence and active status
        var user = await _dbContext.Users
            .AsNoTracking()
            .Select(u => new { u.UserId, u.IsActive, u.RoleId })
            .FirstOrDefaultAsync(u => u.UserId == userId);

        if (user == null || !user.IsActive)
        {
            return new HashSet<string>();
        }

        // 1. Gather all group IDs assigned to user (explicit assignments + baseline role)
        var explicitGroupIds = await _dbContext.UserPermissions
            .AsNoTracking()
            .Where(up => up.UserId == userId && up.PermissionGroupId.HasValue)
            .Select(up => up.PermissionGroupId!.Value)
            .ToListAsync();

        var groupIds = new HashSet<int>(explicitGroupIds);
        if (user.RoleId > 0)
        {
            groupIds.Add(user.RoleId);
        }

        // 2. Fetch all permission names from mapped groups
        var groupPermissions = await _dbContext.PermissionGroupMaps
            .AsNoTracking()
            .Where(pgm => groupIds.Contains(pgm.PermissionGroupId))
            .Select(pgm => pgm.Permission.Name)
            .ToListAsync();

        var effectivePermissions = new HashSet<string>(groupPermissions, StringComparer.OrdinalIgnoreCase);

        // 3. Apply direct user permission overrides (explicit grants and revocations)
        var directOverrides = await _dbContext.UserPermissions
            .AsNoTracking()
            .Where(up => up.UserId == userId && up.PermissionId.HasValue)
            .Select(up => new { PermissionName = up.Permission!.Name, up.IsGranted })
            .ToListAsync();

        foreach (var overrideItem in directOverrides)
        {
            if (overrideItem.IsGranted)
            {
                effectivePermissions.Add(overrideItem.PermissionName);
            }
            else
            {
                // Explicit deny takes precedence over group grants
                effectivePermissions.Remove(overrideItem.PermissionName);
            }
        }

        return effectivePermissions;
    }

    public async Task<PermissionGroup?> GetGroupByNameAsync(string groupName)
    {
        return await _dbContext.PermissionGroups
            .FirstOrDefaultAsync(g => g.GroupName.ToLower() == groupName.ToLower());
    }

    public async Task<PermissionGroup?> GetGroupByIdAsync(int groupId)
    {
        return await _dbContext.PermissionGroups
            .Include(g => g.GroupMaps)
                .ThenInclude(gm => gm.Permission)
            .FirstOrDefaultAsync(g => g.PermissionGroupId == groupId);
    }

    public async Task<IEnumerable<PermissionGroup>> GetAllGroupsAsync()
    {
        return await _dbContext.PermissionGroups
            .OrderBy(g => g.PermissionGroupId)
            .ToListAsync();
    }

    public async Task<IEnumerable<PermissionGroup>> GetAllGroupsWithPermissionsAsync()
    {
        return await _dbContext.PermissionGroups
            .Include(g => g.GroupMaps)
                .ThenInclude(gm => gm.Permission)
            .OrderBy(g => g.PermissionGroupId)
            .ToListAsync();
    }

    public async Task<PermissionGroup> CreateGroupAsync(string groupName, string? description, IEnumerable<int> permissionIds)
    {
        var now = DateTime.UtcNow;
        var group = new PermissionGroup
        {
            GroupName = groupName.Trim(),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            IsSystem = false,
            CreatedAt = now
        };

        await _dbContext.PermissionGroups.AddAsync(group);
        await _dbContext.SaveChangesAsync();

        var distinctPermIds = permissionIds.Distinct().ToList();
        if (distinctPermIds.Count > 0)
        {
            var maps = distinctPermIds.Select(pid => new PermissionGroupMap
            {
                PermissionGroupId = group.PermissionGroupId,
                PermissionId = pid,
                CreatedAt = now
            });
            await _dbContext.PermissionGroupMaps.AddRangeAsync(maps);
            await _dbContext.SaveChangesAsync();
        }

        return group;
    }

    public async Task<bool> UpdateGroupAsync(int groupId, string groupName, string? description, IEnumerable<int> permissionIds)
    {
        var group = await _dbContext.PermissionGroups
            .Include(g => g.GroupMaps)
            .FirstOrDefaultAsync(g => g.PermissionGroupId == groupId);

        if (group == null) return false;

        if (!group.IsSystem)
        {
            group.GroupName = groupName.Trim();
        }
        group.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();

        // Replace mapped permissions
        _dbContext.PermissionGroupMaps.RemoveRange(group.GroupMaps);
        var now = DateTime.UtcNow;
        var distinctPermIds = permissionIds.Distinct().ToList();
        foreach (var pid in distinctPermIds)
        {
            await _dbContext.PermissionGroupMaps.AddAsync(new PermissionGroupMap
            {
                PermissionGroupId = group.PermissionGroupId,
                PermissionId = pid,
                CreatedAt = now
            });
        }

        await _dbContext.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteGroupAsync(int groupId)
    {
        var group = await _dbContext.PermissionGroups
            .Include(g => g.UserPermissions)
            .Include(g => g.GroupMaps)
            .FirstOrDefaultAsync(g => g.PermissionGroupId == groupId);

        if (group == null || group.IsSystem) return false;

        if (group.UserPermissions.Any())
        {
            _dbContext.UserPermissions.RemoveRange(group.UserPermissions);
        }

        _dbContext.PermissionGroups.Remove(group);
        await _dbContext.SaveChangesAsync();
        return true;
    }

    public async Task<User?> GetUserByEmailWithPermissionsAsync(string email)
    {
        if (string.IsNullOrWhiteSpace(email)) return null;
        var normalized = email.Trim().ToLowerInvariant();
        return await _dbContext.Users
            .Include(u => u.Role)
            .Include(u => u.UserPermissions)
                .ThenInclude(up => up.PermissionGroup)
            .Include(u => u.UserPermissions)
                .ThenInclude(up => up.Permission)
            .FirstOrDefaultAsync(u => u.Email.ToLower() == normalized);
    }

    public async Task<User?> GetUserByIdWithPermissionsAsync(int userId)
    {
        return await _dbContext.Users
            .Include(u => u.Role)
            .Include(u => u.UserPermissions)
                .ThenInclude(up => up.PermissionGroup)
            .Include(u => u.UserPermissions)
                .ThenInclude(up => up.Permission)
            .FirstOrDefaultAsync(u => u.UserId == userId);
    }

    public async Task<IEnumerable<User>> GetAllUsersWithPermissionsAsync()
    {
        return await _dbContext.Users
            .Include(u => u.Role)
            .Include(u => u.UserPermissions)
                .ThenInclude(up => up.PermissionGroup)
            .Include(u => u.UserPermissions)
                .ThenInclude(up => up.Permission)
            .AsNoTracking()
            .OrderBy(u => u.FullName)
            .ToListAsync();
    }

    public async Task SyncUserAccessAsync(int userId, IEnumerable<int> selectedGroupIds, IEnumerable<int> selectedPermissionIds)
    {
        var user = await _dbContext.Users
            .Include(u => u.UserPermissions)
            .FirstOrDefaultAsync(u => u.UserId == userId);

        if (user == null) return;

        var now = DateTime.UtcNow;
        var targetGroupIds = selectedGroupIds.Distinct().ToHashSet();
        var targetPermIds = selectedPermissionIds.Distinct().ToHashSet();

        // 1. Replace user's explicit group assignments
        var existingGroupLinks = user.UserPermissions.Where(up => up.PermissionGroupId.HasValue).ToList();
        _dbContext.UserPermissions.RemoveRange(existingGroupLinks);

        foreach (var gid in targetGroupIds)
        {
            await _dbContext.UserPermissions.AddAsync(new UserPermission
            {
                UserId = userId,
                PermissionGroupId = gid,
                IsGranted = true,
                CreatedAt = now
            });
        }

        // 2. Compute baseline permissions granted by all effective groups (selected groups + user's base RoleId)
        var effectiveGroupIds = new HashSet<int>(targetGroupIds);
        if (user.RoleId > 0)
        {
            effectiveGroupIds.Add(user.RoleId);
        }

        var groupGrantedPermIds = (await _dbContext.PermissionGroupMaps
            .AsNoTracking()
            .Where(pgm => effectiveGroupIds.Contains(pgm.PermissionGroupId))
            .Select(pgm => pgm.PermissionId)
            .ToListAsync())
            .ToHashSet();

        // 3. Replace direct permission overrides so effective permissions match targetPermIds exactly
        var existingDirectOverrides = user.UserPermissions.Where(up => up.PermissionId.HasValue).ToList();
        _dbContext.UserPermissions.RemoveRange(existingDirectOverrides);

        // Permissions checked by admin that are NOT in the user's groups -> explicit grant
        foreach (var pid in targetPermIds.Except(groupGrantedPermIds))
        {
            await _dbContext.UserPermissions.AddAsync(new UserPermission
            {
                UserId = userId,
                PermissionId = pid,
                IsGranted = true,
                CreatedAt = now
            });
        }

        // Permissions in the user's groups that were UNCHECKED by admin -> explicit revoke
        foreach (var pid in groupGrantedPermIds.Except(targetPermIds))
        {
            await _dbContext.UserPermissions.AddAsync(new UserPermission
            {
                UserId = userId,
                PermissionId = pid,
                IsGranted = false,
                CreatedAt = now
            });
        }

        await _dbContext.SaveChangesAsync();
    }

    public async Task<IEnumerable<Permission>> GetAllPermissionsAsync()
    {
        return await _dbContext.Permissions
            .OrderBy(p => p.Module)
            .ThenBy(p => p.Name)
            .ToListAsync();
    }

    public async Task<IEnumerable<PermissionGroupMap>> GetGroupMapsAsync(int groupId)
    {
        return await _dbContext.PermissionGroupMaps
            .Include(gm => gm.Permission)
            .Where(gm => gm.PermissionGroupId == groupId)
            .ToListAsync();
    }

    public async Task AssignUserToGroupAsync(int userId, int groupId)
    {
        var existing = await _dbContext.UserPermissions
            .FirstOrDefaultAsync(up => up.UserId == userId && up.PermissionGroupId == groupId);

        if (existing == null)
        {
            await _dbContext.UserPermissions.AddAsync(new UserPermission
            {
                UserId = userId,
                PermissionGroupId = groupId,
                IsGranted = true,
                CreatedAt = DateTime.UtcNow
            });
            await _dbContext.SaveChangesAsync();
        }
    }

    public async Task RemoveUserFromGroupAsync(int userId, int groupId)
    {
        var existing = await _dbContext.UserPermissions
            .FirstOrDefaultAsync(up => up.UserId == userId && up.PermissionGroupId == groupId);

        if (existing != null)
        {
            _dbContext.UserPermissions.Remove(existing);
            await _dbContext.SaveChangesAsync();
        }
    }

    public async Task SetUserDirectPermissionAsync(int userId, int permissionId, bool isGranted)
    {
        var existing = await _dbContext.UserPermissions
            .FirstOrDefaultAsync(up => up.UserId == userId && up.PermissionId == permissionId);

        if (existing != null)
        {
            existing.IsGranted = isGranted;
            _dbContext.UserPermissions.Update(existing);
        }
        else
        {
            await _dbContext.UserPermissions.AddAsync(new UserPermission
            {
                UserId = userId,
                PermissionId = permissionId,
                IsGranted = isGranted,
                CreatedAt = DateTime.UtcNow
            });
        }

        await _dbContext.SaveChangesAsync();
    }

    public async Task RemoveUserDirectPermissionAsync(int userId, int permissionId)
    {
        var existing = await _dbContext.UserPermissions
            .FirstOrDefaultAsync(up => up.UserId == userId && up.PermissionId == permissionId);

        if (existing != null)
        {
            _dbContext.UserPermissions.Remove(existing);
            await _dbContext.SaveChangesAsync();
        }
    }
}
