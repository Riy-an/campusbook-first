namespace CampusBook.Facade.Services;

public class SslCommerzInitRequest
{
    public string TransactionId { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "BDT";
    public string ProductName { get; set; } = string.Empty;
    public string ProductCategory { get; set; } = "Academic Book";
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;
    public string CustomerPhone { get; set; } = "01700000000";
    public string SuccessUrl { get; set; } = string.Empty;
    public string FailUrl { get; set; } = string.Empty;
    public string CancelUrl { get; set; } = string.Empty;
    public string DemoFallbackUrl { get; set; } = string.Empty;
}

public class SslCommerzInitResult
{
    public bool Success { get; set; }
    public string GatewayUrl { get; set; } = string.Empty;
    public bool UsedDemoSimulator { get; set; }
    public string? ErrorMessage { get; set; }
}

public class SslCommerzValidationResult
{
    public bool IsValid { get; set; }
    public string? BankTransactionId { get; set; }
    public string? CardType { get; set; }
    public string? ErrorMessage { get; set; }
}

public interface ISslCommerzService
{
    Task<SslCommerzInitResult> InitiatePaymentAsync(SslCommerzInitRequest request);
    Task<SslCommerzValidationResult> ValidateTransactionAsync(string? validationId, string transactionId, decimal expectedAmount);
}
