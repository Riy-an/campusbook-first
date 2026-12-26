using CampusBook.DataAccess;
using CampusBook.DataAccess.Implementation;
using CampusBook.Entities;
using CampusBook.Facade.Implementation;
using CampusBook.Facade.Services;
using CampusBook.Facade.ViewModels.Books;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace CampusBook.Tests;

public class PaymentAndAnalyticsTests
{
    private static (PaymentFacade paymentFacade, BookFacade bookFacade, AdminFacade adminFacade, ApplicationDbContext context)
        CreateServices(string dbName)
    {
        var context = TestDbContextFactory.Create(dbName);
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SslCommerz:StoreId"] = "demo_campusbook_sandbox",
                ["SslCommerz:StorePassword"] = "demo_password",
                ["SslCommerz:IsSandbox"] = "true",
                ["SslCommerz:DemoFallbackEnabled"] = "true"
            })
            .Build();

        var sslService = new SslCommerzService(config, NullLogger<SslCommerzService>.Instance);
        var paymentFacade = new PaymentFacade(context, sslService, NullLogger<PaymentFacade>.Instance);

        var bookRepo = new BookRepository(context);
        var reqRepo = new BookRequestRepository(context);
        var lookupRepo = new LookupRepository(context);
        var fileStorage = new Mock<IFileStorageService>().Object;
        var wantedRepo = new WantedBookRepository(context);
        var notifRepo = new NotificationRepository(context);
        var bookFacade = new BookFacade(bookRepo, reqRepo, lookupRepo, fileStorage, wantedRepo, notifRepo, NullLogger<BookFacade>.Instance);

        var adminRepo = new AdminRepository(context);
        var auditRepo = new AuditLogRepository(context);
        var permRepo = new PermissionRepository(context);
        var permService = new PermissionService(permRepo, new MemoryCache(new MemoryCacheOptions()), NullLogger<PermissionService>.Instance);
        var auditService = new AuditLogService(auditRepo, NullLogger<AuditLogService>.Instance);
        var adminFacade = new AdminFacade(adminRepo, auditService, permService, context, NullLogger<AdminFacade>.Instance);

        return (paymentFacade, bookFacade, adminFacade, context);
    }

    [Fact]
    public async Task ExclusiveAuction_SupportsMinuteDuration_WorksProperly()
    {
        var (_, bookFacade, _, context) = CreateServices(nameof(ExclusiveAuction_SupportsMinuteDuration_WorksProperly));

        context.Users.Add(new User { UserId = 30, FullName = "Seller", StudentId = "S30", Email = "s30@univ.edu", PasswordHash = "h", RoleId = 1, IsActive = true });
        await context.SaveChangesAsync();

        var before = DateTime.UtcNow;
        var res = await bookFacade.CreateBookAsync(30, new BookCreateViewModel
        {
            Title = "Quick 15-Minute Flash Auction Book",
            Author = "Author",
            CategoryId = 1,
            Condition = BookCondition.New,
            ExchangeType = ExchangeType.ExclusiveAuction,
            Price = 200,
            AuctionDurationDays = 0,
            AuctionDurationHours = 0,
            AuctionDurationMinutes = 15,
            Description = "15 minute flash auction test."
        });

        Assert.True(res.Success);
        var book = await context.Books.FindAsync(res.Data);
        Assert.NotNull(book);
        Assert.True(book.AuctionEndsAt.HasValue);
        var diffMinutes = (book.AuctionEndsAt.Value - before).TotalMinutes;
        Assert.InRange(diffMinutes, 14.5, 16.0);
    }

    [Fact]
    public async Task SslCommerzPayment_SaleBook_GeneratesReceiptAndPopulatesRealTimeAnalytics()
    {
        var (paymentFacade, _, adminFacade, context) = CreateServices(nameof(SslCommerzPayment_SaleBook_GeneratesReceiptAndPopulatesRealTimeAnalytics));

        var seller = new User
        {
            UserId = 40, FullName = "Ayesha Khan", StudentId = "S40", Email = "ayesha@univ.edu", PasswordHash = "h", RoleId = 1, IsActive = true,
            StudentProfile = new StudentProfile { UserId = 40, Department = "CSE", Batch = "2024", UniversityEmail = "ayesha@univ.edu" }
        };
        var buyer = new User
        {
            UserId = 41, FullName = "Tanvir Ahmed", StudentId = "S41", Email = "tanvir@univ.edu", PasswordHash = "h", RoleId = 1, IsActive = true,
            StudentProfile = new StudentProfile { UserId = 41, Department = "EEE", Batch = "2024", UniversityEmail = "tanvir@univ.edu" }
        };
        var otherUser = new User { UserId = 42, FullName = "Stranger", StudentId = "S42", Email = "other@univ.edu", PasswordHash = "h", RoleId = 1, IsActive = true };

        var saleBook = new Book
        {
            BookId = 400, OwnerId = 40, Title = "Clean Architecture", Author = "Robert C. Martin",
            CategoryId = 1, ExchangeType = ExchangeType.Sale, Condition = BookCondition.Good,
            Price = 450, Status = BookStatus.Available, Description = "Great condition.", CreatedAt = DateTime.UtcNow
        };

        context.Users.AddRange(seller, buyer, otherUser);
        context.Books.Add(saleBook);
        await context.SaveChangesAsync();

        // 1. Initiate SSLCommerz checkout (routes to built-in Demo Sandbox URL)
        var initRes = await paymentFacade.InitiateBookPaymentAsync(400, 41, "https://localhost:7041");
        Assert.True(initRes.Success);
        Assert.Contains("/payments/sslcommerz-demo/CB-", initRes.Data);

        var createdTxn = await context.PaymentTransactions.FirstAsync();
        Assert.Equal(PaymentStatus.Pending, createdTxn.Status);

        // 2. Complete SSLCommerz success callback (bKash)
        var completeRes = await paymentFacade.CompletePaymentSuccessAsync(
            createdTxn.TransactionId,
            "DEMO-VAL-12345678",
            "bKash Mobile Banking",
            "bKash",
            "SSL-BD-9999");

        Assert.True(completeRes.Success);
        Assert.NotNull(completeRes.Data);
        Assert.Equal(PaymentStatus.Paid, completeRes.Data.Status);
        Assert.NotNull(completeRes.Data.RequestId);

        // 3. Receipt access control: Buyer, Seller, and Admin can view; stranger cannot
        Assert.NotNull(await paymentFacade.GetReceiptAsync(completeRes.Data.PaymentId, 41, isAdmin: false));
        Assert.NotNull(await paymentFacade.GetReceiptAsync(completeRes.Data.PaymentId, 40, isAdmin: false));
        Assert.NotNull(await paymentFacade.GetReceiptAsync(completeRes.Data.PaymentId, 999, isAdmin: true));
        Assert.Null(await paymentFacade.GetReceiptAsync(completeRes.Data.PaymentId, 42, isAdmin: false));

        // 4. Real-time Admin Analytics reflects revenue, sold count, payment method, and user ranking
        var analytics = await adminFacade.GetAnalyticsAsync();
        Assert.Equal(450m, analytics.TotalSoldRevenue);
        Assert.Equal(1, analytics.PaidPaymentsCount);
        Assert.True(analytics.PaymentMethodBreakdown.ContainsKey("bKash Mobile Banking"));
        Assert.NotEmpty(analytics.TopRankedUsers);
        Assert.Equal("Ayesha Khan", analytics.TopRankedUsers[0].FullName);
        Assert.Equal(1, analytics.TopRankedUsers[0].BooksSold);
        Assert.Equal(450m, analytics.TopRankedUsers[0].TotalRevenueEarned);
    }
}
