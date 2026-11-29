using CampusBook.DataAccess;
using CampusBook.DataAccess.Implementation;
using CampusBook.Entities;
using CampusBook.Facade.Implementation;
using CampusBook.Facade.Services;
using CampusBook.Facade.ViewModels.Admin;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace CampusBook.Tests;

public class PermissionsAndAppealsTests
{
    private static (AdminFacade adminFacade, PermissionService permService, UserFacade userFacade, ApplicationDbContext context)
        CreateServices(string dbName)
    {
        var context = TestDbContextFactory.Create(dbName);
        var adminRepo = new AdminRepository(context);
        var auditRepo = new AuditLogRepository(context);
        var permRepo = new PermissionRepository(context);
        var userRepo = new UserRepository(context);
        var cache = new MemoryCache(new MemoryCacheOptions());
        var permService = new PermissionService(permRepo, cache, NullLogger<PermissionService>.Instance);
        var auditService = new AuditLogService(auditRepo, NullLogger<AuditLogService>.Instance);
        var adminFacade = new AdminFacade(adminRepo, auditService, permService, context, NullLogger<AdminFacade>.Instance);

        var hasher = new PasswordHasher<User>();
        var config = new ConfigurationBuilder().Build();
        var emailSender = new Mock<IEmailSender>().Object;
        var fileStorage = new Mock<IFileStorageService>().Object;
        var userFacade = new UserFacade(userRepo, hasher, emailSender, config, fileStorage, NullLogger<UserFacade>.Instance);

        return (adminFacade, permService, userFacade, context);
    }

    [Fact]
    public async Task PermissionService_CreateEditDeleteCustomRole_WorksCorrectly()
    {
        var (_, permService, _, _) = CreateServices(nameof(PermissionService_CreateEditDeleteCustomRole_WorksCorrectly));

        // Create custom role with specific checkbox permissions (IDs 1, 2, 35)
        var createResult = await permService.CreateRoleAsync("BookReviewer", "Can review books", new[] { 1, 2, 35 });
        Assert.True(createResult.Success);
        Assert.NotNull(createResult.Data);
        var roleId = createResult.Data.PermissionGroupId;

        var fetched = await permService.GetGroupByIdAsync(roleId);
        Assert.NotNull(fetched);
        Assert.Equal("BookReviewer", fetched.GroupName);
        Assert.Equal(3, fetched.GroupMaps.Count);

        // Edit custom role permissions
        var updateResult = await permService.UpdateRoleAsync(roleId, "BookModerator", "Updated desc", new[] { 1, 35, 36, 40 });
        Assert.True(updateResult.Success);

        var updated = await permService.GetGroupByIdAsync(roleId);
        Assert.NotNull(updated);
        Assert.Equal("BookModerator", updated.GroupName);
        Assert.Equal(4, updated.GroupMaps.Count);

        // Delete custom role
        var deleteResult = await permService.DeleteRoleAsync(roleId);
        Assert.True(deleteResult.Success);
        Assert.Null(await permService.GetGroupByIdAsync(roleId));

        // Built-in system role cannot be deleted
        var deleteSystemResult = await permService.DeleteRoleAsync(1);
        Assert.False(deleteSystemResult.Success);
    }

    [Fact]
    public async Task PermissionService_SaveUserAccessByEmail_SyncsExactCheckboxes()
    {
        var (_, permService, _, context) = CreateServices(nameof(PermissionService_SaveUserAccessByEmail_SyncsExactCheckboxes));

        var student = new User
        {
            UserId = 50,
            FullName = "Nadia Rahman",
            StudentId = "23109901",
            Email = "nadia@gmail.com",
            PasswordHash = "hash",
            RoleId = 1,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        context.Users.Add(student);
        await context.SaveChangesAsync();

        // Assign by email with only specific checkbox permissions: Books.View (1), Admin.Books.View (35)
        var saveResult = await permService.SaveUserAccessByEmailAsync("nadia@gmail.com", new[] { 1 }, new[] { 1, 35 });
        Assert.True(saveResult.Success);

        var effective = await permService.GetUserPermissionsAsync(50);
        Assert.Contains("Books.View", effective);
        Assert.Contains("Admin.Books.View", effective);
        // Books.Create (2) was unchecked even though Student role grants it -> must be revoked!
        Assert.DoesNotContain("Books.Create", effective);

        // Non-existent email fails cleanly
        var missingResult = await permService.SaveUserAccessByEmailAsync("nobody@gmail.com", new[] { 1 }, new[] { 1 });
        Assert.False(missingResult.Success);
    }

    [Fact]
    public async Task ThreeReports_AutoRestrictsAccount_LoginShowsRestricted_AppealApprovalRestoresAccess()
    {
        var (adminFacade, _, userFacade, context) = CreateServices(nameof(ThreeReports_AutoRestrictsAccount_LoginShowsRestricted_AppealApprovalRestoresAccess));
        var hasher = new PasswordHasher<User>();

        var reportedUser = new User
        {
            UserId = 100,
            FullName = "Reported Student",
            StudentId = "23108801",
            Email = "reported@gmail.com",
            RoleId = 1,
            IsActive = true,
            IsEmailConfirmed = true,
            CreatedAt = DateTime.UtcNow
        };
        reportedUser.PasswordHash = hasher.HashPassword(reportedUser, "StudentPass123!");

        var reporter = new User
        {
            UserId = 101,
            FullName = "Reporter Student",
            StudentId = "23108802",
            Email = "reporter@gmail.com",
            PasswordHash = "hash",
            RoleId = 1,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        var admin = new User
        {
            UserId = 102,
            FullName = "Campus Admin",
            StudentId = "ADMIN001",
            Email = "admin@campusbook.edu",
            PasswordHash = "hash",
            RoleId = 2,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        var book = new Book
        {
            BookId = 200,
            OwnerId = 100,
            Title = "Operating Systems",
            Author = "Silberschatz",
            CategoryId = 1,
            DepartmentId = 1,
            ExchangeType = ExchangeType.Sale,
            Condition = BookCondition.Good,
            Status = BookStatus.Available,
            Price = 300,
            Description = "Textbook",
            CreatedAt = DateTime.UtcNow
        };

        context.Users.AddRange(reportedUser, reporter, admin);
        context.Books.Add(book);
        await context.SaveChangesAsync();

        // Self-reporting is blocked
        var selfReport = await adminFacade.SubmitReportAsync(100, new CreateReportViewModel
        {
            TargetType = ReportTargetType.User,
            TargetId = 100,
            Reason = "Other Policy Violation",
            Description = "Self report test."
        });
        Assert.False(selfReport.Success);

        // 1st report (User) -> still active, warning says 1 report / 2 more reports
        await adminFacade.SubmitReportAsync(101, new CreateReportViewModel
        {
            TargetType = ReportTargetType.User,
            TargetId = 100,
            Reason = "Inappropriate Content",
            Description = "First report details for testing."
        });
        Assert.True((await context.Users.FindAsync(100))!.IsActive);
        Assert.Equal(1, await adminFacade.GetActiveReportCountForUserAsync(100));
        var warn1 = context.Notifications.Where(n => n.UserId == 100).OrderByDescending(n => n.NotificationId).First();
        Assert.Contains("1 report", warn1.Message);
        Assert.Contains("2 more reports", warn1.Message);

        // 2nd report (Book owned by user 100) -> still active, warning says 2 reports / 1 more report
        await adminFacade.SubmitReportAsync(101, new CreateReportViewModel
        {
            TargetType = ReportTargetType.Book,
            TargetId = 200,
            Reason = "Fraudulent or Fake Listing",
            Description = "Second report details for testing."
        });
        Assert.True((await context.Users.FindAsync(100))!.IsActive);
        Assert.Equal(2, await adminFacade.GetActiveReportCountForUserAsync(100));
        var warn2 = context.Notifications.Where(n => n.UserId == 100).OrderByDescending(n => n.NotificationId).First();
        Assert.Contains("2 reports", warn2.Message);
        Assert.Contains("1 more report", warn2.Message);

        // 3rd report (User) -> automatically restricted!
        await adminFacade.SubmitReportAsync(101, new CreateReportViewModel
        {
            TargetType = ReportTargetType.User,
            TargetId = 100,
            Reason = "Other Policy Violation",
            Description = "Third report details for testing."
        });

        var restrictedUser = await context.Users.FindAsync(100);
        Assert.False(restrictedUser!.IsActive);
        Assert.Contains("3 reports", restrictedUser.SuspensionReason);

        // Login attempt returns IsAccountRestricted = true
        var loginAttempt = await userFacade.ValidateLoginAsync("reported@gmail.com", "StudentPass123!");
        Assert.False(loginAttempt.Success);
        Assert.True(loginAttempt.IsAccountRestricted);
        Assert.False(string.IsNullOrWhiteSpace(loginAttempt.RestrictionReason));

        // Restricted user verifies identity and submits appeal
        var verifyRestricted = await userFacade.ValidateRestrictedAccountAsync("reported@gmail.com", "StudentPass123!");
        Assert.True(verifyRestricted.Success);
        Assert.NotNull(verifyRestricted.Data);

        var appealResult = await adminFacade.SubmitAppealAsync(verifyRestricted.Data.UserId,
            "I apologize for the misunderstanding and promise to follow all CampusBook guidelines going forward.");
        Assert.True(appealResult.Success);

        // Duplicate pending appeal is rejected
        var dupAppeal = await adminFacade.SubmitAppealAsync(verifyRestricted.Data.UserId,
            "Trying to submit a second appeal while first is pending.");
        Assert.False(dupAppeal.Success);

        // Admin views appeals and approves it
        var appealsVm = await adminFacade.GetAppealsAsync(AppealStatus.Pending);
        Assert.Equal(1, appealsVm.PendingCount);
        var appealId = appealsVm.Appeals.First().AppealId;

        var approveResult = await adminFacade.ApproveAppealAsync(appealId, "Reviewed and approved.", 102, "127.0.0.1");
        Assert.True(approveResult.Success);

        // User can now log in again!
        var loginAfterApproval = await userFacade.ValidateLoginAsync("reported@gmail.com", "StudentPass123!");
        Assert.True(loginAfterApproval.Success);
        Assert.NotNull(loginAfterApproval.Data);
    }
}
