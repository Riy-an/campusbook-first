using System.ComponentModel.DataAnnotations;
using CampusBook.Entities;

namespace CampusBook.Facade.ViewModels.Admin;

public class AppealListViewModel
{
    public IEnumerable<AccountAppeal> Appeals { get; set; } = Enumerable.Empty<AccountAppeal>();
    public AppealStatus? StatusFilter { get; set; }
    public int PendingCount { get; set; }
    public int ApprovedCount { get; set; }
    public int RejectedCount { get; set; }
}

public class SubmitAppealViewModel
{
    [Required(ErrorMessage = "Your account email is required.")]
    [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
    [Display(Name = "Account Email")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Your account password is required to verify your identity.")]
    [DataType(DataType.Password)]
    [Display(Name = "Account Password")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please provide an explanation for your appeal.")]
    [StringLength(2000, MinimumLength = 15, ErrorMessage = "Please write at least 15 characters explaining why your account should be restored.")]
    [Display(Name = "Appeal Description")]
    public string Description { get; set; } = string.Empty;

    public string? RestrictionReason { get; set; }
}
