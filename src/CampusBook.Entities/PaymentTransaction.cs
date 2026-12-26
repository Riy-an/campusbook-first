namespace CampusBook.Entities;

public class PaymentTransaction
{
    public int PaymentId { get; set; }
    public string TransactionId { get; set; } = string.Empty;

    public int? RequestId { get; set; }
    public virtual BookRequest? Request { get; set; }

    public int BookId { get; set; }
    public virtual Book Book { get; set; } = null!;

    public int PayerId { get; set; }
    public virtual User Payer { get; set; } = null!;

    public int PayeeId { get; set; }
    public virtual User Payee { get; set; } = null!;

    public decimal Amount { get; set; }
    public string Currency { get; set; } = "BDT";
    public ExchangeType BookListingType { get; set; }

    public string GatewayName { get; set; } = "SSLCommerz Sandbox";
    public string? PaymentMethod { get; set; }
    public string? CardType { get; set; }
    public string? BankTransactionId { get; set; }
    public string? ValidationId { get; set; }

    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PaidAt { get; set; }
}
