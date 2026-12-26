using CampusBook.DataAccess;
using CampusBook.Entities;
using CampusBook.Facade.Common;
using CampusBook.Facade.Interface;
using CampusBook.Facade.Services;
using CampusBook.Facade.ViewModels.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CampusBook.Facade.Implementation;

public class PaymentFacade : IPaymentFacade
{
    private readonly ApplicationDbContext _dbContext;
    private readonly ISslCommerzService _sslCommerzService;
    private readonly ILogger<PaymentFacade> _logger;

    public PaymentFacade(
        ApplicationDbContext dbContext,
        ISslCommerzService sslCommerzService,
        ILogger<PaymentFacade> logger)
    {
        _dbContext = dbContext;
        _sslCommerzService = sslCommerzService;
        _logger = logger;
    }

    public async Task<ServiceResult<string>> InitiateBookPaymentAsync(int bookId, int payerId, string baseUrl)
    {
        var book = await _dbContext.Books
            .Include(b => b.Category)
            .Include(b => b.Owner)
            .FirstOrDefaultAsync(b => b.BookId == bookId);

        if (book == null)
            return ServiceResult<string>.Fail("Book listing not found.");

        if (book.OwnerId == payerId)
            return ServiceResult<string>.Fail("You cannot purchase your own book.");

        if (book.ExchangeType != ExchangeType.Sale)
            return ServiceResult<string>.Fail("Direct checkout is only available for books listed for Sale. For Exclusive Auctions, place a bid to win.");

        if (book.Status != BookStatus.Available)
            return ServiceResult<string>.Fail("This book is no longer available for purchase.");

        if (book.Price <= 0)
            return ServiceResult<string>.Fail("This book does not have a valid payable price.");

        var payer = await _dbContext.Users.Include(u => u.StudentProfile).FirstOrDefaultAsync(u => u.UserId == payerId);
        if (payer == null || !payer.IsActive)
            return ServiceResult<string>.Fail("Your account is not active.");

        return await CreateAndInitiateGatewayAsync(book, null, payer, book.Price, baseUrl);
    }

    public async Task<ServiceResult<string>> InitiateRequestPaymentAsync(int requestId, int payerId, string baseUrl)
    {
        var request = await _dbContext.BookRequests
            .Include(r => r.Book)
                .ThenInclude(b => b.Category)
            .Include(r => r.Book.Owner)
            .FirstOrDefaultAsync(r => r.RequestId == requestId);

        if (request == null)
            return ServiceResult<string>.Fail("Book request not found.");

        if (request.RequesterId != payerId)
            return ServiceResult<string>.Fail("Only the buyer/winning bidder can pay for this request.");

        if (request.Status != RequestStatus.Accepted && request.Status != RequestStatus.Completed)
            return ServiceResult<string>.Fail("Payment is only available after a request is accepted or an exclusive auction is won.");

        var book = request.Book;
        if (book.ExchangeType != ExchangeType.Sale && book.ExchangeType != ExchangeType.ExclusiveAuction)
            return ServiceResult<string>.Fail("Book-for-book exchanges do not require online payment.");

        var alreadyPaid = await _dbContext.PaymentTransactions
            .AnyAsync(p => p.RequestId == requestId && p.Status == PaymentStatus.Paid);

        if (alreadyPaid)
            return ServiceResult<string>.Fail("This transaction has already been paid.");

        var amount = book.IsExclusive && book.CurrentHighestBid.HasValue ? book.CurrentHighestBid.Value : book.Price;
        if (amount <= 0)
            return ServiceResult<string>.Fail("No payable amount found for this listing.");

        var payer = await _dbContext.Users.Include(u => u.StudentProfile).FirstOrDefaultAsync(u => u.UserId == payerId);
        if (payer == null || !payer.IsActive)
            return ServiceResult<string>.Fail("Your account is not active.");

        return await CreateAndInitiateGatewayAsync(book, request.RequestId, payer, amount, baseUrl);
    }

    private async Task<ServiceResult<string>> CreateAndInitiateGatewayAsync(
        Book book, int? requestId, User payer, decimal amount, string baseUrl)
    {
        var tranId = $"CB-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";

        var payment = new PaymentTransaction
        {
            TransactionId = tranId,
            RequestId = requestId,
            BookId = book.BookId,
            PayerId = payer.UserId,
            PayeeId = book.OwnerId,
            Amount = amount,
            Currency = "BDT",
            BookListingType = book.ExchangeType,
            GatewayName = "SSLCommerz Sandbox",
            Status = PaymentStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        await _dbContext.PaymentTransactions.AddAsync(payment);
        await _dbContext.SaveChangesAsync();

        var root = baseUrl.TrimEnd('/');
        var initResult = await _sslCommerzService.InitiatePaymentAsync(new SslCommerzInitRequest
        {
            TransactionId = tranId,
            Amount = amount,
            Currency = "BDT",
            ProductName = book.Title,
            ProductCategory = book.Category?.Name ?? "Academic Book",
            CustomerName = payer.FullName,
            CustomerEmail = payer.Email,
            CustomerPhone = payer.StudentProfile?.PhoneNumber ?? "01700000000",
            SuccessUrl = $"{root}/payments/sslcommerz/success",
            FailUrl = $"{root}/payments/sslcommerz/fail",
            CancelUrl = $"{root}/payments/sslcommerz/cancel",
            DemoFallbackUrl = $"{root}/payments/sslcommerz-demo/{tranId}"
        });

        if (!initResult.Success || string.IsNullOrWhiteSpace(initResult.GatewayUrl))
        {
            payment.Status = PaymentStatus.Failed;
            await _dbContext.SaveChangesAsync();
            return ServiceResult<string>.Fail(initResult.ErrorMessage ?? "Failed to initialize SSLCommerz gateway.");
        }

        if (initResult.UsedDemoSimulator)
        {
            payment.GatewayName = "SSLCommerz Sandbox (Demo)";
            await _dbContext.SaveChangesAsync();
        }

        return ServiceResult<string>.Ok(initResult.GatewayUrl);
    }

    public async Task<DemoGatewayViewModel?> GetDemoGatewayModelAsync(string transactionId, int userId)
    {
        var payment = await _dbContext.PaymentTransactions
            .Include(p => p.Book)
            .Include(p => p.Payer)
            .Include(p => p.Payee)
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.TransactionId == transactionId && p.PayerId == userId);

        if (payment == null || payment.Status != PaymentStatus.Pending)
            return null;

        return new DemoGatewayViewModel
        {
            TransactionId = payment.TransactionId,
            Amount = payment.Amount,
            Currency = payment.Currency,
            BookTitle = payment.Book.Title,
            BookAuthor = payment.Book.Author,
            ListingTypeLabel = payment.BookListingType == ExchangeType.ExclusiveAuction ? "Exclusive Book Auction" : "Book Sale",
            SellerName = payment.Payee.FullName,
            BuyerName = payment.Payer.FullName,
            BuyerEmail = payment.Payer.Email
        };
    }

    public async Task<ServiceResult<PaymentTransaction>> CompletePaymentSuccessAsync(
        string transactionId,
        string? validationId,
        string? paymentMethod,
        string? cardType,
        string? bankTranId)
    {
        var payment = await _dbContext.PaymentTransactions
            .Include(p => p.Book)
            .Include(p => p.Payer)
            .Include(p => p.Payee)
            .FirstOrDefaultAsync(p => p.TransactionId == transactionId);

        if (payment == null)
            return ServiceResult<PaymentTransaction>.Fail("Payment transaction not found.");

        if (payment.Status == PaymentStatus.Paid)
            return ServiceResult<PaymentTransaction>.Ok(payment);

        var validation = await _sslCommerzService.ValidateTransactionAsync(validationId, transactionId, payment.Amount);
        if (!validation.IsValid)
        {
            payment.Status = PaymentStatus.Failed;
            await _dbContext.SaveChangesAsync();
            return ServiceResult<PaymentTransaction>.Fail(validation.ErrorMessage ?? "Payment verification failed.");
        }

        var now = DateTime.UtcNow;
        payment.Status = PaymentStatus.Paid;
        payment.PaidAt = now;
        payment.ValidationId = validationId ?? $"VAL-{Guid.NewGuid().ToString("N")[..10].ToUpperInvariant()}";
        payment.PaymentMethod = !string.IsNullOrWhiteSpace(paymentMethod) ? paymentMethod : (validation.CardType ?? "SSLCommerz");
        payment.CardType = !string.IsNullOrWhiteSpace(cardType) ? cardType : payment.PaymentMethod;
        payment.BankTransactionId = !string.IsNullOrWhiteSpace(bankTranId)
            ? bankTranId
            : (validation.BankTransactionId ?? $"BNK-{Guid.NewGuid().ToString("N")[..10].ToUpperInvariant()}");

        // If paid directly from a Sale book listing (no existing BookRequest), reserve book & create accepted request + chat
        if (!payment.RequestId.HasValue && payment.Book.Status == BookStatus.Available)
        {
            payment.Book.Status = BookStatus.Reserved;
            payment.Book.UpdatedAt = now;

            var acceptedRequest = new BookRequest
            {
                BookId = payment.BookId,
                RequesterId = payment.PayerId,
                Status = RequestStatus.Accepted,
                RequestMessage = $"Paid ৳{payment.Amount:N0} online via {payment.GatewayName} ({payment.PaymentMethod}). Transaction ID: {payment.TransactionId}.",
                CreatedAt = now,
                UpdatedAt = now,
                Conversation = new Conversation { CreatedAt = now }
            };

            await _dbContext.BookRequests.AddAsync(acceptedRequest);
            await _dbContext.SaveChangesAsync();
            payment.RequestId = acceptedRequest.RequestId;
        }

        // Notify both Buyer and Seller with receipt links
        await _dbContext.Notifications.AddAsync(new Notification
        {
            UserId = payment.PayerId,
            Title = "Payment Successful — Receipt Ready",
            Message = $"Your payment of ৳{payment.Amount:N0} for \"{payment.Book.Title}\" via {payment.PaymentMethod} succeeded (TXN: {payment.TransactionId}).",
            Type = NotificationType.General,
            RelatedEntityType = "PaymentTransaction",
            RelatedEntityId = payment.PaymentId,
            NavigationUrl = $"/payments/receipt/{payment.PaymentId}",
            CreatedAt = now
        });

        await _dbContext.Notifications.AddAsync(new Notification
        {
            UserId = payment.PayeeId,
            Title = "Online Payment Received!",
            Message = $"{payment.Payer.FullName} paid ৳{payment.Amount:N0} via {payment.PaymentMethod} for \"{payment.Book.Title}\" (TXN: {payment.TransactionId}).",
            Type = NotificationType.General,
            RelatedEntityType = "PaymentTransaction",
            RelatedEntityId = payment.PaymentId,
            NavigationUrl = $"/payments/receipt/{payment.PaymentId}",
            CreatedAt = now
        });

        await _dbContext.SaveChangesAsync();
        _logger.LogInformation("Payment {TranId} succeeded for Book {BookId} Amount {Amount}", payment.TransactionId, payment.BookId, payment.Amount);

        return ServiceResult<PaymentTransaction>.Ok(payment);
    }

    public async Task<ServiceResult> MarkPaymentFailedOrCancelledAsync(string transactionId, PaymentStatus newStatus)
    {
        var payment = await _dbContext.PaymentTransactions.FirstOrDefaultAsync(p => p.TransactionId == transactionId);
        if (payment == null) return ServiceResult.Fail("Payment transaction not found.");
        if (payment.Status == PaymentStatus.Paid) return ServiceResult.Fail("Cannot modify a completed payment.");

        payment.Status = newStatus;
        await _dbContext.SaveChangesAsync();
        return ServiceResult.Ok();
    }

    public async Task<PaymentTransaction?> GetReceiptAsync(int paymentId, int? viewerUserId, bool isAdmin)
    {
        var payment = await _dbContext.PaymentTransactions
            .Include(p => p.Book)
                .ThenInclude(b => b.Category)
            .Include(p => p.Payer)
                .ThenInclude(u => u.StudentProfile)
            .Include(p => p.Payee)
                .ThenInclude(u => u.StudentProfile)
            .Include(p => p.Request)
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.PaymentId == paymentId);

        if (payment == null) return null;
        if (!isAdmin && (!viewerUserId.HasValue || (payment.PayerId != viewerUserId.Value && payment.PayeeId != viewerUserId.Value)))
        {
            return null;
        }

        return payment;
    }

    public async Task<PaymentTransaction?> GetPaidPaymentForRequestAsync(int requestId)
    {
        return await _dbContext.PaymentTransactions
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.RequestId == requestId && p.Status == PaymentStatus.Paid);
    }

    public async Task<PaymentListViewModel> GetUserPaymentsAsync(int userId)
    {
        var list = await _dbContext.PaymentTransactions
            .Include(p => p.Book)
            .Include(p => p.Payer)
            .Include(p => p.Payee)
            .AsNoTracking()
            .Where(p => p.PayerId == userId || p.PayeeId == userId)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync();

        return BuildListViewModel(list, null, null, false);
    }

    public async Task<PaymentListViewModel> GetAllPaymentsForAdminAsync(PaymentStatus? statusFilter, string? searchTerm)
    {
        var all = await _dbContext.PaymentTransactions
            .Include(p => p.Book)
            .Include(p => p.Payer)
            .Include(p => p.Payee)
            .AsNoTracking()
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync();

        var filtered = all.AsEnumerable();
        if (statusFilter.HasValue)
        {
            filtered = filtered.Where(p => p.Status == statusFilter.Value);
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim().ToLowerInvariant();
            filtered = filtered.Where(p =>
                p.TransactionId.ToLowerInvariant().Contains(term) ||
                p.Book.Title.ToLowerInvariant().Contains(term) ||
                p.Payer.FullName.ToLowerInvariant().Contains(term) ||
                p.Payer.Email.ToLowerInvariant().Contains(term) ||
                p.Payee.FullName.ToLowerInvariant().Contains(term));
        }

        return new PaymentListViewModel
        {
            Transactions = filtered.ToList(),
            StatusFilter = statusFilter,
            SearchTerm = searchTerm,
            TotalPaidVolume = all.Where(p => p.Status == PaymentStatus.Paid).Sum(p => p.Amount),
            PaidCount = all.Count(p => p.Status == PaymentStatus.Paid),
            PendingCount = all.Count(p => p.Status == PaymentStatus.Pending),
            FailedOrCancelledCount = all.Count(p => p.Status == PaymentStatus.Failed || p.Status == PaymentStatus.Cancelled),
            IsAdminView = true
        };
    }

    private static PaymentListViewModel BuildListViewModel(List<PaymentTransaction> list, PaymentStatus? statusFilter, string? search, bool isAdmin)
    {
        return new PaymentListViewModel
        {
            Transactions = list,
            StatusFilter = statusFilter,
            SearchTerm = search,
            TotalPaidVolume = list.Where(p => p.Status == PaymentStatus.Paid).Sum(p => p.Amount),
            PaidCount = list.Count(p => p.Status == PaymentStatus.Paid),
            PendingCount = list.Count(p => p.Status == PaymentStatus.Pending),
            FailedOrCancelledCount = list.Count(p => p.Status == PaymentStatus.Failed || p.Status == PaymentStatus.Cancelled),
            IsAdminView = isAdmin
        };
    }
}
