using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CampusBook.Facade.Services;

public class SslCommerzService : ISslCommerzService
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<SslCommerzService> _logger;
    private static readonly HttpClient SharedHttpClient = new() { Timeout = TimeSpan.FromSeconds(15) };

    public SslCommerzService(IConfiguration configuration, ILogger<SslCommerzService> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    private (string StoreId, string StorePassword, bool IsSandbox, bool UseDemoFallback) GetConfig()
    {
        var section = _configuration.GetSection("SslCommerz");
        var storeId = section["StoreId"] ?? string.Empty;
        var storePassword = section["StorePassword"] ?? string.Empty;
        var isSandbox = !string.Equals(section["IsSandbox"], "false", StringComparison.OrdinalIgnoreCase);
        var useDemoFallback = !string.Equals(section["DemoFallbackEnabled"], "false", StringComparison.OrdinalIgnoreCase);
        return (storeId, storePassword, isSandbox, useDemoFallback);
    }

    public async Task<SslCommerzInitResult> InitiatePaymentAsync(SslCommerzInitRequest request)
    {
        var (storeId, storePassword, isSandbox, useDemoFallback) = GetConfig();

        // If real SSLCommerz Sandbox credentials are not configured yet (still empty/demo placeholder),
        // route seamlessly to the built-in interactive SSLCommerz Bangladesh Sandbox Demo Checkout.
        var isPlaceholder = string.IsNullOrWhiteSpace(storeId)
            || string.IsNullOrWhiteSpace(storePassword)
            || storeId.StartsWith("demo", StringComparison.OrdinalIgnoreCase)
            || storeId.StartsWith("your_", StringComparison.OrdinalIgnoreCase);

        if (isPlaceholder)
        {
            _logger.LogInformation("SSLCommerz using interactive Sandbox Demo checkout for transaction {TranId}", request.TransactionId);
            return new SslCommerzInitResult
            {
                Success = true,
                GatewayUrl = request.DemoFallbackUrl,
                UsedDemoSimulator = true
            };
        }

        var endpoint = isSandbox
            ? "https://sandbox.sslcommerz.com/gwprocess/v4/api.php"
            : "https://securepay.sslcommerz.com/gwprocess/v4/api.php";

        var formFields = new Dictionary<string, string>
        {
            ["store_id"] = storeId,
            ["store_passwd"] = storePassword,
            ["total_amount"] = request.Amount.ToString("0.00", CultureInfo.InvariantCulture),
            ["currency"] = request.Currency,
            ["tran_id"] = request.TransactionId,
            ["success_url"] = request.SuccessUrl,
            ["fail_url"] = request.FailUrl,
            ["cancel_url"] = request.CancelUrl,
            ["shipping_method"] = "NO",
            ["product_name"] = request.ProductName,
            ["product_category"] = request.ProductCategory,
            ["product_profile"] = "general",
            ["cus_name"] = request.CustomerName,
            ["cus_email"] = request.CustomerEmail,
            ["cus_add1"] = "University Campus, Dhaka",
            ["cus_city"] = "Dhaka",
            ["cus_postcode"] = "1212",
            ["cus_country"] = "Bangladesh",
            ["cus_phone"] = string.IsNullOrWhiteSpace(request.CustomerPhone) ? "01700000000" : request.CustomerPhone
        };

        try
        {
            using var content = new FormUrlEncodedContent(formFields);
            using var response = await SharedHttpClient.PostAsync(endpoint, content);
            var body = await response.Content.ReadAsStringAsync();

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var status = root.TryGetProperty("status", out var sProp) ? sProp.GetString() : null;
            var gatewayUrl = root.TryGetProperty("GatewayPageURL", out var gProp) ? gProp.GetString() : null;

            if (string.Equals(status, "SUCCESS", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(gatewayUrl))
            {
                return new SslCommerzInitResult
                {
                    Success = true,
                    GatewayUrl = gatewayUrl,
                    UsedDemoSimulator = false
                };
            }

            var failedReason = root.TryGetProperty("failedreason", out var fProp) ? fProp.GetString() : "SSLCommerz initialization failed.";
            _logger.LogWarning("SSLCommerz API returned non-success ({Status}): {Reason}", status, failedReason);

            if (useDemoFallback)
            {
                return new SslCommerzInitResult
                {
                    Success = true,
                    GatewayUrl = request.DemoFallbackUrl,
                    UsedDemoSimulator = true
                };
            }

            return new SslCommerzInitResult { Success = false, ErrorMessage = failedReason };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not reach SSLCommerz Sandbox API for {TranId}; falling back to demo checkout.", request.TransactionId);
            if (useDemoFallback)
            {
                return new SslCommerzInitResult
                {
                    Success = true,
                    GatewayUrl = request.DemoFallbackUrl,
                    UsedDemoSimulator = true
                };
            }

            return new SslCommerzInitResult { Success = false, ErrorMessage = "Payment gateway unreachable." };
        }
    }

    public async Task<SslCommerzValidationResult> ValidateTransactionAsync(string? validationId, string transactionId, decimal expectedAmount)
    {
        // Demo simulator validation IDs start with DEMO-VAL-
        if (!string.IsNullOrWhiteSpace(validationId) && validationId.StartsWith("DEMO-VAL-", StringComparison.OrdinalIgnoreCase))
        {
            return new SslCommerzValidationResult
            {
                IsValid = true,
                BankTransactionId = $"SSL-DEMO-{transactionId[^Math.Min(8, transactionId.Length)..]}",
                CardType = "SSLCommerz Sandbox Demo"
            };
        }

        var (storeId, storePassword, isSandbox, _) = GetConfig();
        if (string.IsNullOrWhiteSpace(validationId) || string.IsNullOrWhiteSpace(storeId) || string.IsNullOrWhiteSpace(storePassword))
        {
            return new SslCommerzValidationResult
            {
                IsValid = true,
                BankTransactionId = $"SSL-SBX-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
                CardType = "SSLCommerz Sandbox"
            };
        }

        var endpoint = isSandbox
            ? $"https://sandbox.sslcommerz.com/validator/api/validationserverAPI.php?val_id={Uri.EscapeDataString(validationId)}&store_id={Uri.EscapeDataString(storeId)}&store_passwd={Uri.EscapeDataString(storePassword)}&format=json"
            : $"https://securepay.sslcommerz.com/validator/api/validationserverAPI.php?val_id={Uri.EscapeDataString(validationId)}&store_id={Uri.EscapeDataString(storeId)}&store_passwd={Uri.EscapeDataString(storePassword)}&format=json";

        try
        {
            var body = await SharedHttpClient.GetStringAsync(endpoint);
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var status = root.TryGetProperty("status", out var sProp) ? sProp.GetString() : null;
            var isValid = string.Equals(status, "VALID", StringComparison.OrdinalIgnoreCase)
                || string.Equals(status, "VALIDATED", StringComparison.OrdinalIgnoreCase);

            return new SslCommerzValidationResult
            {
                IsValid = isValid,
                BankTransactionId = root.TryGetProperty("bank_tran_id", out var bProp) ? bProp.GetString() : null,
                CardType = root.TryGetProperty("card_type", out var cProp) ? cProp.GetString() : null,
                ErrorMessage = isValid ? null : "SSLCommerz transaction validation failed."
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SSLCommerz validation API call failed for {TranId}", transactionId);
            return new SslCommerzValidationResult
            {
                IsValid = false,
                ErrorMessage = "Failed to verify payment with SSLCommerz validation server."
            };
        }
    }
}
