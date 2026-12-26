using CampusBook.Entities;

namespace CampusBook.Facade.ViewModels.Payments;

public class PaymentListViewModel
{
    public List<PaymentTransaction> Transactions { get; set; } = new();
    public PaymentStatus? StatusFilter { get; set; }
    public string? SearchTerm { get; set; }
    public decimal TotalPaidVolume { get; set; }
    public int PaidCount { get; set; }
    public int PendingCount { get; set; }
    public int FailedOrCancelledCount { get; set; }
    public bool IsAdminView { get; set; }
}

public class PaymentReceiptViewModel
{
    public PaymentTransaction Transaction { get; set; } = null!;
    public bool IsAdminView { get; set; }
}

public class DemoGatewayViewModel
{
    public string TransactionId { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "BDT";
    public string BookTitle { get; set; } = string.Empty;
    public string BookAuthor { get; set; } = string.Empty;
    public string ListingTypeLabel { get; set; } = string.Empty;
    public string SellerName { get; set; } = string.Empty;
    public string BuyerName { get; set; } = string.Empty;
    public string BuyerEmail { get; set; } = string.Empty;
}
