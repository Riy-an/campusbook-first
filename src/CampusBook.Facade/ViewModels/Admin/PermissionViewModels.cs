using System.ComponentModel.DataAnnotations;
using CampusBook.Entities;

namespace CampusBook.Facade.ViewModels.Admin;

public class PermissionManagementViewModel
{
    public IEnumerable<PermissionGroup> Groups { get; set; } = Enumerable.Empty<PermissionGroup>();
    public IEnumerable<Permission> Permissions { get; set; } = Enumerable.Empty<Permission>();
    public Dictionary<string, List<Permission>> PermissionsByModule { get; set; } = new();
    public List<UserAccessSummaryItem> UserAccessList { get; set; } = new();
    public List<string> AllUserEmails { get; set; } = new();
}

public class UserAccessSummaryItem
{
    public int UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string StudentId { get; set; } = string.Empty;
    public string BaseRole { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public List<string> AssignedGroups { get; set; } = new();
    public List<string> EffectivePermissions { get; set; } = new();
    public int DirectGrantCount { get; set; }
    public int DirectRevokeCount { get; set; }
}

public class RoleFormViewModel
{
    public int PermissionGroupId { get; set; }

    [Required(ErrorMessage = "Role name is required.")]
    [StringLength(50, MinimumLength = 2)]
    public string GroupName { get; set; } = string.Empty;

    [StringLength(250)]
    public string? Description { get; set; }

    public bool IsSystem { get; set; }
    public List<int> SelectedPermissionIds { get; set; } = new();
    public Dictionary<string, List<Permission>> PermissionsByModule { get; set; } = new();
}

public class UserAccessEditViewModel
{
    public int UserId { get; set; }
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "User email is required.")]
    [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
    public string Email { get; set; } = string.Empty;

    public string StudentId { get; set; } = string.Empty;
    public string BaseRole { get; set; } = string.Empty;
    public List<int> SelectedGroupIds { get; set; } = new();
    public List<int> SelectedPermissionIds { get; set; } = new();
    public IEnumerable<PermissionGroup> AllGroups { get; set; } = Enumerable.Empty<PermissionGroup>();
    public Dictionary<string, List<Permission>> PermissionsByModule { get; set; } = new();
}
