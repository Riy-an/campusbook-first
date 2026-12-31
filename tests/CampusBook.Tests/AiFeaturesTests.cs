using System.Reflection;
using CampusBook.DataAccess;
using CampusBook.DataAccess.Implementation;
using CampusBook.Entities;
using CampusBook.Facade.Implementation;
using CampusBook.Facade.Services;
using CampusBook.Facade.ViewModels.Ai;
using CampusBook.Web.UI.Controllers;
using CampusBook.Web.UI.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using AppPermissions = CampusBook.Framework.Permissions;

namespace CampusBook.Tests;

public class AiFeaturesTests
{
    private sealed class FakeGeminiClient : IGeminiClient
    {
        public bool IsConfigured { get; set; }
        public Func<string, string, bool, string?>? Handler { get; set; }

        public Task<string?> GenerateAsync(
            string systemInstruction,
            string userPrompt,
            bool jsonResponse,
            float temperature = 0.2f,
            CancellationToken ct = default)
        {
            if (!IsConfigured || Handler == null)
            {
                return Task.FromResult<string?>(null);
            }

            return Task.FromResult(Handler(systemInstruction, userPrompt, jsonResponse));
        }
    }

    private static (AiAssistantFacade aiFacade, ApplicationDbContext context) CreateServices(
        string dbName,
        IGeminiClient geminiClient)
    {
        var context = TestDbContextFactory.Create(dbName);
        var bookRepo = new BookRepository(context);
        var lookupRepo = new LookupRepository(context);
        var adminRepo = new AdminRepository(context);
        var auditRepo = new AuditLogRepository(context);
        var permRepo = new PermissionRepository(context);
        var cache = new MemoryCache(new MemoryCacheOptions());
        var permService = new PermissionService(permRepo, cache, NullLogger<PermissionService>.Instance);
        var auditService = new AuditLogService(auditRepo, NullLogger<AuditLogService>.Instance);
        var adminFacade = new AdminFacade(adminRepo, auditService, permService, context, NullLogger<AdminFacade>.Instance);

        var aiFacade = new AiAssistantFacade(
            geminiClient,
            bookRepo,
            lookupRepo,
            adminRepo,
            adminFacade,
            cache,
            NullLogger<AiAssistantFacade>.Instance);

        return (aiFacade, context);
    }

    [Fact]
    public void SemanticTextMatcher_TokenizesPermissionNames()
    {
        var tokens = SemanticTextMatcher.Tokenize("Requests.ViewOwn");

        Assert.Contains(tokens, t => t.StartsWith("request", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("view", tokens);
        Assert.Contains("own", tokens);
    }

    [Fact]
    public async Task BookAssistant_Fallback_ParsesPriceTypeCondition()
    {
        var fake = new FakeGeminiClient { IsConfigured = false };
        var (aiFacade, context) = CreateServices(nameof(BookAssistant_Fallback_ParsesPriceTypeCondition), fake);

        context.Users.Add(new User
        {
            UserId = 101,
            FullName = "Student Owner",
            StudentId = "CSE-101",
            Email = "owner101@univ.edu",
            PasswordHash = "hash",
            RoleId = 1,
            IsActive = true
        });

        // Matching: DBMS book, Exchange, Fair condition
        context.Books.Add(new Book
        {
            BookId = 501,
            Title = "Database Management System Concepts",
            Author = "Silberschatz",
            CategoryId = 1,
            DepartmentId = 1,
            Condition = BookCondition.Fair,
            ExchangeType = ExchangeType.Exchange,
            Price = 0,
            Status = BookStatus.Available,
            OwnerId = 101,
            Description = "Covers SQL, normalization, and transactions.",
            CreatedAt = DateTime.UtcNow
        });

        // Non-matching: Poor condition (worse than Fair)
        context.Books.Add(new Book
        {
            BookId = 502,
            Title = "Database Management System Lab Manual",
            Author = "Author B",
            CategoryId = 1,
            DepartmentId = 1,
            Condition = BookCondition.Poor,
            ExchangeType = ExchangeType.Exchange,
            Price = 0,
            Status = BookStatus.Available,
            OwnerId = 101,
            Description = "Heavily torn pages.",
            CreatedAt = DateTime.UtcNow
        });

        // Non-matching: Sale above 250 taka
        context.Books.Add(new Book
        {
            BookId = 503,
            Title = "Database Management System Premium",
            Author = "Elmasri",
            CategoryId = 1,
            DepartmentId = 1,
            Condition = BookCondition.New,
            ExchangeType = ExchangeType.Sale,
            Price = 650,
            Status = BookStatus.Available,
            OwnerId = 101,
            Description = "Brand new hardcover.",
            CreatedAt = DateTime.UtcNow
        });

        await context.SaveChangesAsync();

        var result = await aiFacade.AskBookAssistantAsync(
            "database management system book under 250 taka exchange fair condition");

        Assert.False(result.UsedAi);
        Assert.NotEmpty(result.AppliedFilters);
        Assert.Single(result.Books);
        Assert.Equal(501, result.Books[0].BookId);
        Assert.All(result.Books, b =>
        {
            Assert.True((int)b.Condition <= (int)BookCondition.Fair);
            Assert.True(b.ExchangeType == ExchangeType.Exchange || b.Price <= 250);
        });
    }

    [Fact]
    public async Task BookAssistant_UsesAiIntent_AndIgnoresUnknownCategory()
    {
        var fake = new FakeGeminiClient
        {
            IsConfigured = true,
            Handler = (_, _, jsonResp) => jsonResp
                ? "{\"keywords\":[\"Algorithms\"],\"category\":\"Nonexistent\",\"department\":null,\"minPrice\":null,\"maxPrice\":300,\"listingType\":\"Sale\",\"condition\":null,\"sort\":\"price_asc\"}"
                : "Here are the matching algorithm books under ৳300."
        };
        var (aiFacade, context) = CreateServices(nameof(BookAssistant_UsesAiIntent_AndIgnoresUnknownCategory), fake);

        context.Users.Add(new User
        {
            UserId = 102,
            FullName = "Seller 102",
            StudentId = "CSE-102",
            Email = "s102@univ.edu",
            PasswordHash = "hash",
            RoleId = 1,
            IsActive = true
        });
        context.Books.AddRange(
            new Book
            {
                BookId = 601,
                Title = "Introduction to Algorithms",
                Author = "CLRS",
                CategoryId = 1,
                Condition = BookCondition.Good,
                ExchangeType = ExchangeType.Sale,
                Price = 240,
                Status = BookStatus.Available,
                OwnerId = 102,
                Description = "Classic textbook.",
                CreatedAt = DateTime.UtcNow
            },
            new Book
            {
                BookId = 602,
                Title = "Advanced Algorithms",
                Author = "Kleinberg",
                CategoryId = 1,
                Condition = BookCondition.New,
                ExchangeType = ExchangeType.Sale,
                Price = 550,
                Status = BookStatus.Available,
                OwnerId = 102,
                Description = "Expensive edition.",
                CreatedAt = DateTime.UtcNow
            });
        await context.SaveChangesAsync();

        var result = await aiFacade.AskBookAssistantAsync("algorithms book under 300");

        Assert.True(result.UsedAi);
        Assert.DoesNotContain(result.AppliedFilters, f => f.Contains("Nonexistent", StringComparison.OrdinalIgnoreCase));
        Assert.Single(result.Books);
        Assert.Equal(601, result.Books[0].BookId);
    }

    [Fact]
    public async Task SuggestClassification_Fallback_PicksComputerScienceForDbms()
    {
        var fake = new FakeGeminiClient { IsConfigured = false };
        var (aiFacade, _) = CreateServices(nameof(SuggestClassification_Fallback_PicksComputerScienceForDbms), fake);

        var suggestion = await aiFacade.SuggestClassificationAsync(new ClassificationRequest
        {
            Title = "Database Management Systems",
            Author = "Ramakrishnan",
            Description = "Comprehensive guide to SQL, relational database design, programming, and software indexing."
        });

        Assert.False(suggestion.UsedAi);
        Assert.Equal(1, suggestion.CategoryId);
        Assert.Contains("Computer Science", suggestion.CategoryName, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SuggestClassification_DiscardsInvalidAiIds()
    {
        var fake = new FakeGeminiClient
        {
            IsConfigured = true,
            Handler = (_, _, _) => "{\"categoryId\":9999,\"departmentId\":8888,\"confidence\":\"high\",\"reason\":\"Guessed\"}"
        };
        var (aiFacade, _) = CreateServices(nameof(SuggestClassification_DiscardsInvalidAiIds), fake);

        var suggestion = await aiFacade.SuggestClassificationAsync(new ClassificationRequest
        {
            Title = "Unclassified Mystery Booklet",
            Description = "General notes without any academic keywords."
        });

        Assert.NotEqual(9999, suggestion.CategoryId);
        Assert.NotEqual(8888, suggestion.DepartmentId);
    }

    [Fact]
    public async Task AdminInsights_Fallback_ProducesSummaryWithoutAi()
    {
        var fake = new FakeGeminiClient { IsConfigured = false };
        var (aiFacade, context) = CreateServices(nameof(AdminInsights_Fallback_ProducesSummaryWithoutAi), fake);

        context.Users.Add(new User
        {
            UserId = 105,
            FullName = "Active Seller",
            StudentId = "CSE-105",
            Email = "s105@univ.edu",
            PasswordHash = "hash",
            RoleId = 1,
            IsActive = true
        });
        context.Books.Add(new Book
        {
            BookId = 701,
            Title = "Operating Systems",
            Author = "Tanenbaum",
            CategoryId = 1,
            Condition = BookCondition.Good,
            ExchangeType = ExchangeType.Sale,
            Price = 300,
            Status = BookStatus.Available,
            OwnerId = 105,
            Description = "OS textbook",
            CreatedAt = DateTime.UtcNow.AddDays(-45)
        });
        await context.SaveChangesAsync();

        var insights = await aiFacade.GetAdminInsightsAsync(forceRefresh: true);

        Assert.False(insights.UsedAi);
        Assert.False(string.IsNullOrWhiteSpace(insights.Headline));
        Assert.False(string.IsNullOrWhiteSpace(insights.Summary));
        Assert.NotEmpty(insights.Recommendations);
    }

    [Theory]
    [InlineData(nameof(AiController.BookAssistant))]
    [InlineData(nameof(AiController.SuggestClassification))]
    [InlineData(nameof(AiController.AdminInsightsRefresh))]
    public void AiController_PostActions_HaveAntiForgery(string actionName)
    {
        var method = typeof(AiController).GetMethod(actionName);
        Assert.NotNull(method);
        var antiForgery = method!.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>();
        Assert.NotNull(antiForgery);
    }

    [Fact]
    public void AdminSearchCatalog_RanksPermissionAndBanUserAccurately()
    {
        var allAdminPerms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            AppPermissions.Admin.DashboardView,
            AppPermissions.Admin.StudentsView,
            AppPermissions.Admin.StudentsSuspend,
            AppPermissions.Admin.StudentsVerify,
            AppPermissions.Admin.PermissionsView,
            AppPermissions.Admin.PermissionsManage
        };

        var dbPermissions = new List<Permission>
        {
            new() { PermissionId = 7, Name = "Requests.ViewOwn", Module = "Requests", Description = "View sent and received exchange requests" },
            new() { PermissionId = 8, Name = "Books.Create", Module = "Books", Description = "Create and publish new book listings" }
        };

        var permResults = AdminSearchCatalog.ScoreStaticAndPermissions("Requests.ViewOwn", allAdminPerms, dbPermissions);
        Assert.NotEmpty(permResults);
        Assert.Equal("Requests.ViewOwn", permResults[0].Title);
        Assert.Equal("Permission", permResults[0].Section);

        var banResults = AdminSearchCatalog.ScoreStaticAndPermissions("ban user", allAdminPerms, dbPermissions);
        Assert.NotEmpty(banResults);
        Assert.Contains(banResults.Take(3), r => r.Id is "admin-students" or "admin-students-suspended");
    }
}
