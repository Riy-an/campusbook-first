namespace CampusBook.Entities;

public class AccountAppeal
{
    public int AppealId { get; set; }

    public int UserId { get; set; }
    public virtual User User { get; set; } = null!;

    public string? RestrictionReason { get; set; }
    public string Description { get; set; } = string.Empty;

    public AppealStatus Status { get; set; } = AppealStatus.Pending;

    public string? AdminNotes { get; set; }
    public int? ReviewedByAdminId { get; set; }
    public virtual User? ReviewedByAdmin { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
}
