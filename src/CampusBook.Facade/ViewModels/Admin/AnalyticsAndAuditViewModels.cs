using CampusBook.Entities;

namespace CampusBook.Facade.ViewModels.Admin;

public class UserRankingItem
{
    public int Rank { get; set; }
    public int UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string StudentId { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public int BooksSold { get; set; }
    public int BooksExchanged { get; set; }
    public int ListingsCount { get; set; }
    public decimal TotalRevenueEarned { get; set; }
    public double AverageRating { get; set; }
    public int ActivityScore { get; set; }
}

public class AnalyticsDashboardViewModel
{
    public int TotalStudents { get; set; }
    public int VerifiedStudents { get; set; }
    public int SuspendedStudents { get; set; }

    public int TotalBooks { get; set; }
    public int CompletedSales { get; set; }
    public int CompletedExchanges { get; set; }
    public int ExclusiveAuctionsCount { get; set; }
    public int ActiveExclusiveAuctionsCount { get; set; }

    public decimal TotalSoldRevenue { get; set; }
    public int PaidPaymentsCount { get; set; }
    public decimal TotalPaidOnlineVolume { get; set; }

    public int TotalRequests { get; set; }
    public int AcceptedRequests { get; set; }
    public int RejectedRequests { get; set; }
    public int CancelledRequests { get; set; }

    public int TotalReports { get; set; }
    public int ResolvedReports { get; set; }

    public DateTime GeneratedAtUtc { get; set; } = DateTime.UtcNow;

    public Dictionary<string, int> RegistrationTrends { get; set; } = new();
    public Dictionary<string, int> TransactionTrends { get; set; } = new();
    public Dictionary<string, int> CategoryDistribution { get; set; } = new();
    public Dictionary<string, decimal> MonthlySoldRevenue { get; set; } = new();
    public Dictionary<string, int> MonthlySoldCount { get; set; } = new();
    public Dictionary<string, int> MonthlyExchangeCount { get; set; } = new();
    public Dictionary<string, int> PaymentMethodBreakdown { get; set; } = new();
    public List<UserRankingItem> TopRankedUsers { get; set; } = new();
}

public class AuditLogListViewModel
{
    public IEnumerable<AuditLog> Logs { get; set; } = new List<AuditLog>();
    public int TotalCount { get; set; }
    public int PageIndex { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public int TotalPages => (int)Math.Ceiling((double)TotalCount / PageSize);

    public string? Action { get; set; }
    public int? AdminUserId { get; set; }
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }
}
