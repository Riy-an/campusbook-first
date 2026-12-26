using System.Text;
using CampusBook.DataAccess;
using CampusBook.DataAccess.Interface;
using CampusBook.Entities;
using CampusBook.Facade.Common;
using CampusBook.Facade.Interface;
using CampusBook.Facade.Services;
using CampusBook.Facade.ViewModels.Admin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CampusBook.Facade.Implementation;

public class AdminFacade : IAdminFacade
{
    private readonly IAdminRepository _adminRepo;
    private readonly IAuditLogService _auditLogService;
    private readonly IPermissionService _permissionService;
    private readonly ApplicationDbContext _dbContext;
    private readonly ILogger<AdminFacade> _logger;

    public AdminFacade(
        IAdminRepository adminRepo,
        IAuditLogService auditLogService,
        IPermissionService permissionService,
        ApplicationDbContext dbContext,
        ILogger<AdminFacade> logger)
    {
        _adminRepo = adminRepo;
        _auditLogService = auditLogService;
        _permissionService = permissionService;
        _dbContext = dbContext;
        _logger = logger;
    }

    // --- Dashboard ---
    public async Task<AdminDashboardViewModel> GetDashboardAsync()
    {
        var (totalStudents, activeStudents, suspendedStudents, verifiedStudents, pendingStudents, rejectedStudents) =
            await _adminRepo.GetStudentMetricCountsAsync();

        var (totalBooks, availableBooks, reservedBooks, completedBooks, inactiveBooks) =
            await _adminRepo.GetBookMetricCountsAsync();

        var (totalRequests, pendingRequests, acceptedRequests, rejectedRequests, cancelledRequests, completedRequests) =
            await _adminRepo.GetRequestMetricCountsAsync();

        var (completedSales, completedExchanges) =
            await _adminRepo.GetCompletedTransactionCountsAsync();

        var (totalReports, pendingReports, resolvedReports) =
            await _adminRepo.GetReportMetricCountsAsync();

        var recentStudents = await _adminRepo.GetRecentStudentsAsync(5);
        var recentBooks = await _adminRepo.GetRecentBooksAsync(5);
        var recentRequests = await _adminRepo.GetRecentRequestsAsync(5);
        var recentReports = await _adminRepo.GetRecentReportsAsync(5);
        var categoryDistribution = await _adminRepo.GetCategoryDistributionAsync();

        return new AdminDashboardViewModel
        {
            TotalStudents = totalStudents,
            ActiveStudents = activeStudents,
            SuspendedStudents = suspendedStudents,
            VerifiedStudents = verifiedStudents,
            PendingVerificationStudents = pendingStudents,
            RejectedVerificationStudents = rejectedStudents,

            TotalBooks = totalBooks,
            AvailableBooks = availableBooks,
            ReservedBooks = reservedBooks,
            CompletedBooks = completedBooks,
            InactiveBooks = inactiveBooks,

            TotalRequests = totalRequests,
            PendingRequests = pendingRequests,
            AcceptedRequests = acceptedRequests,
            RejectedRequests = rejectedRequests,
            CancelledRequests = cancelledRequests,
            CompletedRequests = completedRequests,
            CompletedSales = completedSales,
            CompletedExchanges = completedExchanges,

            TotalReports = totalReports,
            PendingReports = pendingReports,
            ResolvedReports = resolvedReports,

            RecentStudents = recentStudents,
            RecentBooks = recentBooks,
            RecentRequests = recentRequests,
            RecentReports = recentReports,
            CategoryDistribution = categoryDistribution
        };
    }

    // --- Students ---
    public async Task<StudentListViewModel> GetStudentsPagedAsync(
        string? search,
        bool? isActive,
        StudentVerificationStatus? verificationStatus,
        string? sortBy,
        int pageIndex,
        int pageSize)
    {
        var (items, totalCount) = await _adminRepo.GetStudentsPagedAsync(search, isActive, verificationStatus, sortBy, pageIndex, pageSize);

        return new StudentListViewModel
        {
            Students = items,
            TotalCount = totalCount,
            PageIndex = pageIndex,
            PageSize = pageSize,
            SearchTerm = search,
            IsActive = isActive,
            VerificationStatus = verificationStatus,
            SortBy = sortBy
        };
    }

    public async Task<StudentDetailsViewModel?> GetStudentDetailsAsync(int userId)
    {
        var user = await _adminRepo.GetStudentDetailsAsync(userId);
        if (user == null) return null;

        var permissions = await _permissionService.GetUserPermissionsAsync(userId);
        var completedExchanges = await _dbContext.BookRequests
            .CountAsync(r => (r.RequesterId == userId || r.Book.OwnerId == userId) && r.Status == RequestStatus.Completed);

        return new StudentDetailsViewModel
        {
            User = user,
            TotalListings = user.Books.Count,
            TotalSentRequests = user.SentRequests.Count,
            CompletedExchanges = completedExchanges,
            EffectivePermissions = permissions
        };
    }

    public async Task<ServiceResult> VerifyStudentAsync(int userId, StudentVerificationStatus status, string? notes, int adminId, string? ipAddress)
    {
        var success = await _adminRepo.VerifyStudentAsync(userId, status, notes, adminId);
        if (!success)
        {
            return ServiceResult.Fail("Student profile could not be found.");
        }

        await _auditLogService.LogAsync(
            adminId,
            status == StudentVerificationStatus.Verified ? "Student.Verified" : "Student.VerificationRejected",
            "StudentProfile",
            userId.ToString(),
            $"Status: {status}; Notes: {notes ?? "N/A"}",
            ipAddress);

        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> SuspendStudentAsync(int userId, string reason, int adminId, string? ipAddress)
    {
        if (userId == adminId)
        {
            return ServiceResult.Fail("Administrators cannot suspend their own account.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return ServiceResult.Fail("A valid suspension reason is required.");
        }

        var success = await _adminRepo.SuspendStudentAsync(userId, reason, adminId);
        if (!success)
        {
            return ServiceResult.Fail("User account could not be found.");
        }

        // Invalidate permissions cache immediately to evict cookie authorization
        _permissionService.InvalidateUserPermissionsCache(userId);

        await _auditLogService.LogAsync(
            adminId,
            "Student.Suspended",
            "User",
            userId.ToString(),
            $"Reason: {reason}",
            ipAddress);

        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> ReactivateStudentAsync(int userId, int adminId, string? ipAddress)
    {
        var success = await _adminRepo.ReactivateStudentAsync(userId, adminId);
        if (!success)
        {
            return ServiceResult.Fail("User account could not be found.");
        }

        _permissionService.InvalidateUserPermissionsCache(userId);

        await _auditLogService.LogAsync(
            adminId,
            "Student.Reactivated",
            "User",
            userId.ToString(),
            "Account reactivated by administrator.",
            ipAddress);

        return ServiceResult.Ok();
    }

    // --- Book Moderation ---
    public async Task<BookModerationListViewModel> GetBooksPagedAsync(string? search, int? categoryId, BookStatus? status, int pageIndex, int pageSize)
    {
        var (items, totalCount) = await _adminRepo.GetBooksPagedAsync(search, categoryId, status, pageIndex, pageSize);
        var categories = await _dbContext.BookCategories.OrderBy(c => c.Name).ToListAsync();

        return new BookModerationListViewModel
        {
            Books = items,
            TotalCount = totalCount,
            PageIndex = pageIndex,
            PageSize = pageSize,
            SearchTerm = search,
            CategoryId = categoryId,
            Status = status,
            Categories = categories
        };
    }

    public async Task<Book?> GetBookDetailsAsync(int bookId)
    {
        return await _adminRepo.GetBookDetailsAsync(bookId);
    }

    public async Task<ServiceResult> ModerateBookAsync(int bookId, BookStatus status, string? reason, int adminId, string? ipAddress)
    {
        var book = await _adminRepo.GetBookDetailsAsync(bookId);
        if (book == null)
        {
            return ServiceResult.Fail("Book listing could not be found.");
        }

        if (book.Status == BookStatus.Reserved && status == BookStatus.Inactive)
        {
            _logger.LogWarning("Admin {AdminId} archived reserved book {BookId}", adminId, bookId);
        }

        var success = await _adminRepo.ModerateBookAsync(bookId, status, reason, adminId);
        if (!success)
        {
            return ServiceResult.Fail("Could not update listing status.");
        }

        var actionName = status switch
        {
            BookStatus.Available => "Book.Approved",
            BookStatus.Inactive => "Book.Archived",
            _ => "Book.Moderated"
        };

        await _auditLogService.LogAsync(
            adminId,
            actionName,
            "Book",
            bookId.ToString(),
            $"Status set to {status}. Reason: {reason ?? "N/A"}",
            ipAddress);

        return ServiceResult.Ok();
    }

    // --- Classifications ---
    public async Task<CategoryManagementViewModel> GetCategoriesAsync()
    {
        var categories = await _adminRepo.GetCategoriesWithCountsAsync();
        return new CategoryManagementViewModel { Categories = categories };
    }

    public async Task<CategoryEditViewModel?> GetCategoryForEditAsync(int id)
    {
        var cat = await _dbContext.BookCategories.FindAsync(id);
        if (cat == null) return null;

        return new CategoryEditViewModel
        {
            CategoryId = cat.CategoryId,
            Name = cat.Name,
            Description = cat.Description,
            IsActive = cat.IsActive
        };
    }

    public async Task<ServiceResult> SaveCategoryAsync(CategoryEditViewModel model, int adminId, string? ipAddress)
    {
        if (await _adminRepo.CategoryExistsAsync(model.Name, model.CategoryId > 0 ? model.CategoryId : null))
        {
            return ServiceResult.Fail($"A category with the name '{model.Name}' already exists.");
        }

        if (model.CategoryId > 0)
        {
            var category = await _dbContext.BookCategories.FindAsync(model.CategoryId);
            if (category == null) return ServiceResult.Fail("Category not found.");

            category.Name = model.Name.Trim();
            category.Description = model.Description?.Trim();
            category.IsActive = model.IsActive;

            await _dbContext.SaveChangesAsync();

            await _auditLogService.LogAsync(adminId, "Category.Updated", "BookCategory", category.CategoryId.ToString(), $"Updated name: {category.Name}", ipAddress);
        }
        else
        {
            var category = new BookCategory
            {
                Name = model.Name.Trim(),
                Description = model.Description?.Trim(),
                IsActive = model.IsActive,
                CreatedAt = DateTime.UtcNow
            };

            await _dbContext.BookCategories.AddAsync(category);
            await _dbContext.SaveChangesAsync();

            await _auditLogService.LogAsync(adminId, "Category.Created", "BookCategory", category.CategoryId.ToString(), $"Created category: {category.Name}", ipAddress);
        }

        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> ToggleCategoryStatusAsync(int id, int adminId, string? ipAddress)
    {
        var category = await _dbContext.BookCategories.FindAsync(id);
        if (category == null) return ServiceResult.Fail("Category not found.");

        category.IsActive = !category.IsActive;
        await _dbContext.SaveChangesAsync();

        await _auditLogService.LogAsync(adminId, "Category.StatusToggled", "BookCategory", id.ToString(), $"Active: {category.IsActive}", ipAddress);
        return ServiceResult.Ok();
    }

    public async Task<DepartmentManagementViewModel> GetDepartmentsAsync()
    {
        var depts = await _adminRepo.GetDepartmentsWithCountsAsync();
        return new DepartmentManagementViewModel { Departments = depts };
    }

    public async Task<DepartmentEditViewModel?> GetDepartmentForEditAsync(int id)
    {
        var dept = await _dbContext.Departments.FindAsync(id);
        if (dept == null) return null;

        return new DepartmentEditViewModel
        {
            DepartmentId = dept.DepartmentId,
            Name = dept.Name,
            Code = dept.Code,
            IsActive = dept.IsActive
        };
    }

    public async Task<ServiceResult> SaveDepartmentAsync(DepartmentEditViewModel model, int adminId, string? ipAddress)
    {
        if (model.DepartmentId > 0)
        {
            var dept = await _dbContext.Departments.FindAsync(model.DepartmentId);
            if (dept == null) return ServiceResult.Fail("Department not found.");

            dept.Name = model.Name.Trim();
            dept.Code = model.Code.Trim().ToUpperInvariant();
            dept.IsActive = model.IsActive;

            await _dbContext.SaveChangesAsync();
            await _auditLogService.LogAsync(adminId, "Department.Updated", "Department", dept.DepartmentId.ToString(), $"Updated: {dept.Code}", ipAddress);
        }
        else
        {
            var dept = new Department
            {
                Name = model.Name.Trim(),
                Code = model.Code.Trim().ToUpperInvariant(),
                IsActive = model.IsActive
            };

            await _dbContext.Departments.AddAsync(dept);
            await _dbContext.SaveChangesAsync();
            await _auditLogService.LogAsync(adminId, "Department.Created", "Department", dept.DepartmentId.ToString(), $"Created: {dept.Code}", ipAddress);
        }

        return ServiceResult.Ok();
    }

    public async Task<CourseManagementViewModel> GetCoursesAsync(int? departmentId)
    {
        var courses = await _adminRepo.GetCoursesAsync(departmentId);
        var departments = await _dbContext.Departments.OrderBy(d => d.Name).ToListAsync();

        return new CourseManagementViewModel
        {
            Courses = courses,
            Departments = departments,
            SelectedDepartmentId = departmentId
        };
    }

    public async Task<CourseEditViewModel?> GetCourseForEditAsync(int id)
    {
        var course = await _dbContext.Courses.FindAsync(id);
        if (course == null) return null;

        return new CourseEditViewModel
        {
            CourseId = course.CourseId,
            DepartmentId = course.DepartmentId,
            CourseCode = course.CourseCode,
            CourseName = course.CourseName,
            IsActive = course.IsActive
        };
    }

    public async Task<ServiceResult> SaveCourseAsync(CourseEditViewModel model, int adminId, string? ipAddress)
    {
        if (await _adminRepo.CourseExistsAsync(model.DepartmentId, model.CourseCode, model.CourseId > 0 ? model.CourseId : null))
        {
            return ServiceResult.Fail($"Course code '{model.CourseCode}' already exists for this department.");
        }

        if (model.CourseId > 0)
        {
            var course = await _dbContext.Courses.FindAsync(model.CourseId);
            if (course == null) return ServiceResult.Fail("Course not found.");

            course.DepartmentId = model.DepartmentId;
            course.CourseCode = model.CourseCode.Trim().ToUpperInvariant();
            course.CourseName = model.CourseName.Trim();
            course.IsActive = model.IsActive;

            await _dbContext.SaveChangesAsync();
            await _auditLogService.LogAsync(adminId, "Course.Updated", "Course", course.CourseId.ToString(), $"Updated: {course.CourseCode}", ipAddress);
        }
        else
        {
            var course = new Course
            {
                DepartmentId = model.DepartmentId,
                CourseCode = model.CourseCode.Trim().ToUpperInvariant(),
                CourseName = model.CourseName.Trim(),
                IsActive = model.IsActive,
                CreatedAt = DateTime.UtcNow
            };

            await _dbContext.Courses.AddAsync(course);
            await _dbContext.SaveChangesAsync();
            await _auditLogService.LogAsync(adminId, "Course.Created", "Course", course.CourseId.ToString(), $"Created: {course.CourseCode}", ipAddress);
        }

        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> ToggleCourseStatusAsync(int id, int adminId, string? ipAddress)
    {
        var course = await _dbContext.Courses.FindAsync(id);
        if (course == null) return ServiceResult.Fail("Course not found.");

        course.IsActive = !course.IsActive;
        await _dbContext.SaveChangesAsync();
        await _auditLogService.LogAsync(adminId, "Course.StatusToggled", "Course", id.ToString(), $"Active: {course.IsActive}", ipAddress);
        return ServiceResult.Ok();
    }

    // --- Requests & Exchanges ---
    public async Task<RequestMonitoringListViewModel> GetRequestsPagedAsync(string? search, RequestStatus? status, ExchangeType? type, int pageIndex, int pageSize)
    {
        var (items, totalCount) = await _adminRepo.GetRequestsPagedAsync(search, status, type, pageIndex, pageSize);

        return new RequestMonitoringListViewModel
        {
            Requests = items,
            TotalCount = totalCount,
            PageIndex = pageIndex,
            PageSize = pageSize,
            SearchTerm = search,
            Status = status,
            Type = type
        };
    }

    public async Task<BookRequest?> GetRequestDetailsAsync(int requestId)
    {
        return await _adminRepo.GetRequestDetailsAsync(requestId);
    }

    public async Task<ServiceResult> CancelRequestAsAdminAsync(int requestId, string reason, int adminId, string? ipAddress)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return ServiceResult.Fail("A cancellation reason is required.");
        }

        var success = await _adminRepo.CancelRequestAsAdminAsync(requestId, reason, adminId);
        if (!success)
        {
            return ServiceResult.Fail("Request could not be cancelled. Completed transactions cannot be cancelled.");
        }

        await _auditLogService.LogAsync(adminId, "Request.AdminCancelled", "BookRequest", requestId.ToString(), $"Reason: {reason}", ipAddress);
        return ServiceResult.Ok();
    }

    // --- Reports ---
    public async Task<ReportListViewModel> GetReportsPagedAsync(ReportStatus? status, ReportTargetType? targetType, int pageIndex, int pageSize)
    {
        var (items, totalCount) = await _adminRepo.GetReportsPagedAsync(status, targetType, pageIndex, pageSize);

        return new ReportListViewModel
        {
            Reports = items,
            TotalCount = totalCount,
            PageIndex = pageIndex,
            PageSize = pageSize,
            Status = status,
            TargetType = targetType
        };
    }

    public async Task<Report?> GetReportDetailsAsync(int reportId)
    {
        return await _adminRepo.GetReportDetailsAsync(reportId);
    }

    public async Task<ServiceResult> ResolveReportAsync(int reportId, string resolutionNotes, int adminId, string? ipAddress)
    {
        if (string.IsNullOrWhiteSpace(resolutionNotes))
        {
            return ServiceResult.Fail("Resolution notes are required.");
        }

        var success = await _adminRepo.UpdateReportStatusAsync(reportId, ReportStatus.Resolved, resolutionNotes, adminId);
        if (!success) return ServiceResult.Fail("Report not found.");

        await _auditLogService.LogAsync(adminId, "Report.Resolved", "Report", reportId.ToString(), $"Notes: {resolutionNotes}", ipAddress);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> DismissReportAsync(int reportId, string resolutionNotes, int adminId, string? ipAddress)
    {
        if (string.IsNullOrWhiteSpace(resolutionNotes))
        {
            return ServiceResult.Fail("Resolution notes are required.");
        }

        var success = await _adminRepo.UpdateReportStatusAsync(reportId, ReportStatus.Dismissed, resolutionNotes, adminId);
        if (!success) return ServiceResult.Fail("Report not found.");

        await _auditLogService.LogAsync(adminId, "Report.Dismissed", "Report", reportId.ToString(), $"Notes: {resolutionNotes}", ipAddress);
        return ServiceResult.Ok();
    }

    public async Task<List<ReportableUserOption>> GetReportableUsersAsync(int excludeUserId)
    {
        return await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.IsActive && u.RoleId != 2 && u.UserId != excludeUserId)
            .OrderBy(u => u.FullName)
            .Select(u => new ReportableUserOption
            {
                UserId = u.UserId,
                FullName = u.FullName,
                Email = u.Email,
                StudentId = u.StudentId
            })
            .ToListAsync();
    }

    public async Task<int> GetActiveReportCountForUserAsync(int userId)
    {
        if (userId <= 0) return 0;

        var lastApprovedAppealAt = await _dbContext.AccountAppeals
            .AsNoTracking()
            .Where(a => a.UserId == userId && a.Status == AppealStatus.Approved && a.ReviewedAt.HasValue)
            .OrderByDescending(a => a.ReviewedAt)
            .Select(a => a.ReviewedAt)
            .FirstOrDefaultAsync();

        var reportCountQuery = _dbContext.Reports
            .AsNoTracking()
            .Where(r => r.Status != ReportStatus.Dismissed &&
                        (r.ReportedUserId == userId ||
                         (r.TargetType == ReportTargetType.User && r.TargetId == userId)));

        if (lastApprovedAppealAt.HasValue)
        {
            reportCountQuery = reportCountQuery.Where(r => r.CreatedAt > lastApprovedAppealAt.Value);
        }

        return await reportCountQuery.CountAsync();
    }

    public async Task<ServiceResult> SubmitReportAsync(int reporterId, CreateReportViewModel model)
    {
        if (model.TargetId <= 0)
        {
            return ServiceResult.Fail("Please select a user or item to report.");
        }

        // Resolve the target user who is being reported (directly or via book/message)
        int? reportedUserId = null;
        if (model.TargetType == ReportTargetType.User)
        {
            reportedUserId = model.TargetId;
        }
        else if (model.TargetType == ReportTargetType.Book)
        {
            reportedUserId = await _dbContext.Books
                .AsNoTracking()
                .Where(b => b.BookId == model.TargetId)
                .Select(b => (int?)b.OwnerId)
                .FirstOrDefaultAsync();
        }
        else if (model.TargetType == ReportTargetType.Message)
        {
            reportedUserId = await _dbContext.Messages
                .AsNoTracking()
                .Where(m => m.MessageId == model.TargetId)
                .Select(m => (int?)m.SenderId)
                .FirstOrDefaultAsync();
        }

        if (reportedUserId.HasValue && reportedUserId.Value == reporterId)
        {
            return ServiceResult.Fail("You cannot submit a report against your own account.");
        }

        var report = new Report
        {
            ReporterId = reporterId,
            TargetType = model.TargetType,
            TargetId = model.TargetId,
            ReportedUserId = reportedUserId,
            Reason = model.Reason.Trim(),
            Description = model.Description.Trim(),
            Status = ReportStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        await _adminRepo.AddReportAsync(report);

        // Notify the reported user with a dynamic warning countdown, or auto-restrict at 3 reports
        if (reportedUserId.HasValue && reportedUserId.Value > 0)
        {
            var targetUser = await _dbContext.Users.FirstOrDefaultAsync(u => u.UserId == reportedUserId.Value);
            if (targetUser != null && targetUser.IsActive && targetUser.RoleId != 2)
            {
                var activeReportCount = await GetActiveReportCountForUserAsync(targetUser.UserId);

                if (activeReportCount >= 3)
                {
                    targetUser.IsActive = false;
                    targetUser.SuspensionReason = $"Account automatically restricted after receiving {activeReportCount} reports.";
                    targetUser.SuspendedAt = DateTime.UtcNow;
                    targetUser.SuspendedByAdminId = null;

                    await _dbContext.Notifications.AddAsync(new Notification
                    {
                        UserId = targetUser.UserId,
                        Title = "Account Restricted (3 Reports Reached)",
                        Message = $"Your account has been automatically restricted after receiving {activeReportCount} reports. You may submit an appeal to the administrator for review.",
                        Type = NotificationType.General,
                        NavigationUrl = "/account/appeal",
                        IsRead = false,
                        CreatedAt = DateTime.UtcNow
                    });

                    await _dbContext.SaveChangesAsync();
                    _permissionService.InvalidateUserPermissionsCache(targetUser.UserId);

                    await _auditLogService.LogAsync(
                        null,
                        "User.AutoRestricted",
                        "User",
                        targetUser.UserId.ToString(),
                        $"Account automatically restricted after reaching {activeReportCount} reports.",
                        null);

                    _logger.LogWarning("User {UserId} ({Email}) automatically restricted after reaching {Count} reports.",
                        targetUser.UserId, targetUser.Email, activeReportCount);
                }
                else if (activeReportCount > 0)
                {
                    var remaining = 3 - activeReportCount;
                    var reportWord = activeReportCount == 1 ? "report" : "reports";
                    var remainingWord = remaining == 1 ? "report" : "reports";

                    await _dbContext.Notifications.AddAsync(new Notification
                    {
                        UserId = targetUser.UserId,
                        Title = $"Account Warning: {activeReportCount} {(activeReportCount == 1 ? "Report" : "Reports")} Received",
                        Message = $"Warning: You have received {activeReportCount} {reportWord} (Reason: {report.Reason}). If you receive {remaining} more {remainingWord}, your account will be restricted.",
                        Type = NotificationType.General,
                        NavigationUrl = "/dashboard",
                        IsRead = false,
                        CreatedAt = DateTime.UtcNow
                    });

                    await _dbContext.SaveChangesAsync();
                }
            }
        }

        return ServiceResult.Ok();
    }

    // --- Account Appeals ---
    public async Task<ServiceResult> SubmitAppealAsync(int userId, string description)
    {
        if (string.IsNullOrWhiteSpace(description) || description.Trim().Length < 15)
        {
            return ServiceResult.Fail("Please provide at least 15 characters explaining why your account should be restored.");
        }

        var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.UserId == userId);
        if (user == null)
        {
            return ServiceResult.Fail("Account not found.");
        }

        if (user.IsActive)
        {
            return ServiceResult.Fail("Your account is currently active and does not require an appeal.");
        }

        var hasPending = await _dbContext.AccountAppeals
            .AnyAsync(a => a.UserId == userId && a.Status == AppealStatus.Pending);

        if (hasPending)
        {
            return ServiceResult.Fail("You already have a pending appeal under review by an administrator. Please wait for a decision.");
        }

        var appeal = new AccountAppeal
        {
            UserId = userId,
            RestrictionReason = user.SuspensionReason,
            Description = description.Trim(),
            Status = AppealStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        await _dbContext.AccountAppeals.AddAsync(appeal);
        await _dbContext.SaveChangesAsync();

        _logger.LogInformation("User {UserId} submitted an account restriction appeal (AppealId: {AppealId})", userId, appeal.AppealId);
        return ServiceResult.Ok();
    }

    public async Task<AppealListViewModel> GetAppealsAsync(AppealStatus? statusFilter)
    {
        var allCounts = await _dbContext.AccountAppeals
            .AsNoTracking()
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync();

        var query = _dbContext.AccountAppeals
            .Include(a => a.User)
                .ThenInclude(u => u.StudentProfile)
            .Include(a => a.ReviewedByAdmin)
            .AsNoTracking()
            .AsQueryable();

        if (statusFilter.HasValue)
        {
            query = query.Where(a => a.Status == statusFilter.Value);
        }

        var appeals = await query
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync();

        return new AppealListViewModel
        {
            Appeals = appeals,
            StatusFilter = statusFilter,
            PendingCount = allCounts.FirstOrDefault(c => c.Status == AppealStatus.Pending)?.Count ?? 0,
            ApprovedCount = allCounts.FirstOrDefault(c => c.Status == AppealStatus.Approved)?.Count ?? 0,
            RejectedCount = allCounts.FirstOrDefault(c => c.Status == AppealStatus.Rejected)?.Count ?? 0
        };
    }

    public async Task<ServiceResult> ApproveAppealAsync(int appealId, string? adminNotes, int adminId, string? ipAddress)
    {
        var appeal = await _dbContext.AccountAppeals
            .Include(a => a.User)
            .FirstOrDefaultAsync(a => a.AppealId == appealId);

        if (appeal == null)
        {
            return ServiceResult.Fail("Appeal not found.");
        }

        if (appeal.Status != AppealStatus.Pending)
        {
            return ServiceResult.Fail("This appeal has already been reviewed.");
        }

        var now = DateTime.UtcNow;
        appeal.Status = AppealStatus.Approved;
        appeal.AdminNotes = string.IsNullOrWhiteSpace(adminNotes) ? "Appeal approved. Account reactivated." : adminNotes.Trim();
        appeal.ReviewedByAdminId = adminId;
        appeal.ReviewedAt = now;

        // Restore user account access
        appeal.User.IsActive = true;
        appeal.User.SuspensionReason = null;
        appeal.User.SuspendedAt = null;
        appeal.User.SuspendedByAdminId = null;

        // Notify the user
        await _dbContext.Notifications.AddAsync(new Notification
        {
            UserId = appeal.UserId,
            Title = "Account Appeal Approved",
            Message = "Your restriction appeal was approved by an administrator. Your CampusBook account is active again.",
            Type = NotificationType.General,
            IsRead = false,
            CreatedAt = now
        });

        await _dbContext.SaveChangesAsync();
        _permissionService.InvalidateUserPermissionsCache(appeal.UserId);

        await _auditLogService.LogAsync(
            adminId,
            "Appeal.Approved",
            "AccountAppeal",
            appealId.ToString(),
            $"Approved appeal for User {appeal.UserId} ({appeal.User.Email}). Notes: {appeal.AdminNotes}",
            ipAddress);

        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> RejectAppealAsync(int appealId, string adminNotes, int adminId, string? ipAddress)
    {
        if (string.IsNullOrWhiteSpace(adminNotes))
        {
            return ServiceResult.Fail("Please provide notes explaining why the appeal was rejected.");
        }

        var appeal = await _dbContext.AccountAppeals
            .Include(a => a.User)
            .FirstOrDefaultAsync(a => a.AppealId == appealId);

        if (appeal == null)
        {
            return ServiceResult.Fail("Appeal not found.");
        }

        if (appeal.Status != AppealStatus.Pending)
        {
            return ServiceResult.Fail("This appeal has already been reviewed.");
        }

        appeal.Status = AppealStatus.Rejected;
        appeal.AdminNotes = adminNotes.Trim();
        appeal.ReviewedByAdminId = adminId;
        appeal.ReviewedAt = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync();

        await _auditLogService.LogAsync(
            adminId,
            "Appeal.Rejected",
            "AccountAppeal",
            appealId.ToString(),
            $"Rejected appeal for User {appeal.UserId} ({appeal.User.Email}). Notes: {appeal.AdminNotes}",
            ipAddress);

        return ServiceResult.Ok();
    }

    // --- Reviews ---
    public async Task<ReviewModerationListViewModel> GetReviewsPagedAsync(bool? isHidden, int pageIndex, int pageSize)
    {
        var (items, totalCount) = await _adminRepo.GetReviewsPagedAsync(isHidden, pageIndex, pageSize);

        return new ReviewModerationListViewModel
        {
            Reviews = items,
            TotalCount = totalCount,
            PageIndex = pageIndex,
            PageSize = pageSize,
            IsHidden = isHidden
        };
    }

    public async Task<ServiceResult> SetReviewVisibilityAsync(int reviewId, bool isHidden, string? reason, int adminId, string? ipAddress)
    {
        var success = await _adminRepo.SetReviewVisibilityAsync(reviewId, isHidden, reason, adminId);
        if (!success) return ServiceResult.Fail("Review not found.");

        var action = isHidden ? "Review.Hidden" : "Review.Restored";
        await _auditLogService.LogAsync(adminId, action, "ExchangeReview", reviewId.ToString(), $"Hidden: {isHidden}; Reason: {reason ?? "N/A"}", ipAddress);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> SubmitReviewAsync(int reviewerId, CreateReviewViewModel model)
    {
        var request = await _dbContext.BookRequests
            .Include(r => r.Book)
            .FirstOrDefaultAsync(r => r.RequestId == model.RequestId);

        if (request == null || request.Status != RequestStatus.Completed)
        {
            return ServiceResult.Fail("Reviews can only be submitted for completed exchanges.");
        }

        // Verify participant
        var isParticipant = request.RequesterId == reviewerId || request.Book.OwnerId == reviewerId;
        if (!isParticipant)
        {
            return ServiceResult.Fail("You can only review exchanges in which you participated.");
        }

        // Check if already reviewed
        var alreadyReviewed = await _dbContext.ExchangeReviews
            .AnyAsync(r => r.RequestId == model.RequestId && r.ReviewerId == reviewerId);

        if (alreadyReviewed)
        {
            return ServiceResult.Fail("You have already reviewed this exchange.");
        }

        var reviewedUserId = request.RequesterId == reviewerId ? request.Book.OwnerId : request.RequesterId;

        var review = new ExchangeReview
        {
            RequestId = model.RequestId,
            ReviewerId = reviewerId,
            ReviewedUserId = reviewedUserId,
            Rating = Math.Clamp(model.Rating, 1, 5),
            Comment = model.Comment.Trim(),
            IsHidden = false,
            CreatedAt = DateTime.UtcNow
        };

        await _adminRepo.AddReviewAsync(review);
        return ServiceResult.Ok();
    }

    // --- Analytics ---
    public async Task<AnalyticsDashboardViewModel> GetAnalyticsAsync()
    {
        var (totalStudents, _, suspendedStudents, verifiedStudents, _, _) = await _adminRepo.GetStudentMetricCountsAsync();
        var (totalBooks, _, _, _, _) = await _adminRepo.GetBookMetricCountsAsync();
        var (totalRequests, _, acceptedRequests, rejectedRequests, cancelledRequests, _) = await _adminRepo.GetRequestMetricCountsAsync();
        var (completedSales, completedExchanges) = await _adminRepo.GetCompletedTransactionCountsAsync();
        var (totalReports, _, resolvedReports) = await _adminRepo.GetReportMetricCountsAsync();

        var regTrends = await _adminRepo.GetRegistrationTrendsAsync(6);
        var transTrends = await _adminRepo.GetTransactionTrendsAsync(6);
        var catDist = await _adminRepo.GetCategoryDistributionAsync();

        var now = DateTime.UtcNow;
        var exclusiveTotal = await _dbContext.Books.AsNoTracking().CountAsync(b => b.IsExclusive);
        var activeExclusive = await _dbContext.Books.AsNoTracking().CountAsync(b =>
            b.IsExclusive && !b.AuctionFinalized && b.Status == BookStatus.Available && b.AuctionEndsAt.HasValue && b.AuctionEndsAt.Value > now);

        // Online payment analytics
        var paidPayments = await _dbContext.PaymentTransactions
            .AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Paid)
            .ToListAsync();

        var paidOnlineVolume = paidPayments.Sum(p => p.Amount);
        var paidRequestIds = paidPayments.Where(p => p.RequestId.HasValue).Select(p => p.RequestId!.Value).ToHashSet();

        // Completed sale/auction requests (including offline handovers)
        var completedRequests = await _dbContext.BookRequests
            .Include(r => r.Book)
            .AsNoTracking()
            .Where(r => r.Status == RequestStatus.Completed)
            .ToListAsync();

        var unpaidCompletedSalesRevenue = completedRequests
            .Where(r => (r.Book.ExchangeType == ExchangeType.Sale || r.Book.ExchangeType == ExchangeType.ExclusiveAuction) && !paidRequestIds.Contains(r.RequestId))
            .Sum(r => r.Book.Price);

        var totalSoldRevenue = paidOnlineVolume + unpaidCompletedSalesRevenue;
        var totalSoldBooksCount = Math.Max(completedSales, paidPayments.Count);

        // Monthly 6-month series for Sold Revenue (BDT), Sold Count, and Exchange Quantity
        var monthlySoldRevenue = new Dictionary<string, decimal>();
        var monthlySoldCount = new Dictionary<string, int>();
        var monthlyExchangeCount = new Dictionary<string, int>();

        for (int i = 5; i >= 0; i--)
        {
            var mStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-i);
            var mEnd = mStart.AddMonths(1);
            var label = mStart.ToString("MMM yyyy");

            var monthPaid = paidPayments.Where(p => (p.PaidAt ?? p.CreatedAt) >= mStart && (p.PaidAt ?? p.CreatedAt) < mEnd).ToList();
            var monthComp = completedRequests.Where(r => (r.UpdatedAt ?? r.CreatedAt) >= mStart && (r.UpdatedAt ?? r.CreatedAt) < mEnd).ToList();

            var monthUnpaidSales = monthComp
                .Where(r => (r.Book.ExchangeType == ExchangeType.Sale || r.Book.ExchangeType == ExchangeType.ExclusiveAuction) && !paidRequestIds.Contains(r.RequestId))
                .ToList();

            monthlySoldRevenue[label] = monthPaid.Sum(p => p.Amount) + monthUnpaidSales.Sum(r => r.Book.Price);
            monthlySoldCount[label] = monthPaid.Count + monthUnpaidSales.Count;
            monthlyExchangeCount[label] = monthComp.Count(r => r.Book.ExchangeType == ExchangeType.Exchange);
        }

        // Payment method breakdown
        var methodBreakdown = paidPayments
            .GroupBy(p => string.IsNullOrWhiteSpace(p.PaymentMethod) ? "SSLCommerz" : p.PaymentMethod!)
            .OrderByDescending(g => g.Count())
            .ToDictionary(g => g.Key, g => g.Count());

        // Real-time User Ranking (Top 8 students by completed sales, exchanges, listings, and reviews)
        var students = await _dbContext.Users
            .Include(u => u.StudentProfile)
            .Include(u => u.Books)
            .Include(u => u.ReviewsReceived)
            .AsNoTracking()
            .Where(u => u.RoleId == 1)
            .ToListAsync();

        var rankings = new List<UserRankingItem>();
        foreach (var s in students)
        {
            var soldFromPaid = paidPayments.Count(p => p.PayeeId == s.UserId);
            var soldFromCompleted = completedRequests.Count(r => r.Book.OwnerId == s.UserId &&
                (r.Book.ExchangeType == ExchangeType.Sale || r.Book.ExchangeType == ExchangeType.ExclusiveAuction) && !paidRequestIds.Contains(r.RequestId));
            var booksSold = soldFromPaid + soldFromCompleted;

            var booksExchanged = completedRequests.Count(r =>
                r.Book.ExchangeType == ExchangeType.Exchange && (r.Book.OwnerId == s.UserId || r.RequesterId == s.UserId));

            var revenueEarned = paidPayments.Where(p => p.PayeeId == s.UserId).Sum(p => p.Amount)
                + completedRequests.Where(r => r.Book.OwnerId == s.UserId &&
                    (r.Book.ExchangeType == ExchangeType.Sale || r.Book.ExchangeType == ExchangeType.ExclusiveAuction) && !paidRequestIds.Contains(r.RequestId))
                    .Sum(r => r.Book.Price);

            var visibleReviews = s.ReviewsReceived.Where(rev => !rev.IsHidden).ToList();
            var avgRating = visibleReviews.Count > 0 ? Math.Round(visibleReviews.Average(rev => rev.Rating), 1) : 0.0;
            var listingsCount = s.Books.Count;
            var score = (booksSold * 15) + (booksExchanged * 15) + (listingsCount * 3) + (int)Math.Round(avgRating * 5);

            rankings.Add(new UserRankingItem
            {
                UserId = s.UserId,
                FullName = s.FullName,
                StudentId = s.StudentId,
                Department = s.StudentProfile?.Department ?? "General",
                BooksSold = booksSold,
                BooksExchanged = booksExchanged,
                ListingsCount = listingsCount,
                TotalRevenueEarned = revenueEarned,
                AverageRating = avgRating,
                ActivityScore = score
            });
        }

        var topRanked = rankings
            .OrderByDescending(r => r.ActivityScore)
            .ThenByDescending(r => r.TotalRevenueEarned)
            .ThenBy(r => r.FullName)
            .Take(8)
            .ToList();

        for (int i = 0; i < topRanked.Count; i++)
        {
            topRanked[i].Rank = i + 1;
        }

        return new AnalyticsDashboardViewModel
        {
            TotalStudents = totalStudents,
            VerifiedStudents = verifiedStudents,
            SuspendedStudents = suspendedStudents,
            TotalBooks = totalBooks,
            CompletedSales = totalSoldBooksCount,
            CompletedExchanges = completedExchanges,
            ExclusiveAuctionsCount = exclusiveTotal,
            ActiveExclusiveAuctionsCount = activeExclusive,
            TotalSoldRevenue = totalSoldRevenue,
            PaidPaymentsCount = paidPayments.Count,
            TotalPaidOnlineVolume = paidOnlineVolume,
            TotalRequests = totalRequests,
            AcceptedRequests = acceptedRequests,
            RejectedRequests = rejectedRequests,
            CancelledRequests = cancelledRequests,
            TotalReports = totalReports,
            ResolvedReports = resolvedReports,
            GeneratedAtUtc = now,
            RegistrationTrends = regTrends,
            TransactionTrends = transTrends,
            CategoryDistribution = catDist,
            MonthlySoldRevenue = monthlySoldRevenue,
            MonthlySoldCount = monthlySoldCount,
            MonthlyExchangeCount = monthlyExchangeCount,
            PaymentMethodBreakdown = methodBreakdown,
            TopRankedUsers = topRanked
        };
    }

    public async Task<byte[]> ExportStudentsCsvAsync()
    {
        var students = await _dbContext.Users
            .Include(u => u.StudentProfile)
            .Where(u => u.RoleId == 1)
            .OrderByDescending(u => u.CreatedAt)
            .AsNoTracking()
            .ToListAsync();

        var sb = new StringBuilder();
        sb.AppendLine("UserId,FullName,StudentId,PersonalEmail,UniversityEmail,Department,Batch,VerificationStatus,IsActive,CreatedAt");

        foreach (var s in students)
        {
            var p = s.StudentProfile;
            sb.AppendLine($"\"{s.UserId}\",\"{EscapeCsv(s.FullName)}\",\"{EscapeCsv(s.StudentId)}\",\"{EscapeCsv(s.Email)}\",\"{EscapeCsv(p?.UniversityEmail)}\",\"{EscapeCsv(p?.Department)}\",\"{EscapeCsv(p?.Batch)}\",\"{p?.VerificationStatus}\",\"{s.IsActive}\",\"{s.CreatedAt:yyyy-MM-dd HH:mm:ss}\"");
        }

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    public async Task<byte[]> ExportTransactionsCsvAsync()
    {
        var requests = await _dbContext.BookRequests
            .Include(r => r.Book)
            .Include(r => r.Requester)
            .Include(r => r.Book.Owner)
            .Where(r => r.Status == RequestStatus.Completed)
            .OrderByDescending(r => r.CreatedAt)
            .AsNoTracking()
            .ToListAsync();

        var sb = new StringBuilder();
        sb.AppendLine("RequestId,BookTitle,ListingType,Price,OwnerName,RequesterName,Status,CreatedAt,UpdatedAt");

        foreach (var r in requests)
        {
            sb.AppendLine($"\"{r.RequestId}\",\"{EscapeCsv(r.Book.Title)}\",\"{r.Book.ExchangeType}\",\"{r.Book.Price}\",\"{EscapeCsv(r.Book.Owner.FullName)}\",\"{EscapeCsv(r.Requester.FullName)}\",\"{r.Status}\",\"{r.CreatedAt:yyyy-MM-dd HH:mm:ss}\",\"{r.UpdatedAt:yyyy-MM-dd HH:mm:ss}\"");
        }

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    private static string EscapeCsv(string? val)
    {
        if (string.IsNullOrEmpty(val)) return string.Empty;
        return val.Replace("\"", "\"\"");
    }
}
