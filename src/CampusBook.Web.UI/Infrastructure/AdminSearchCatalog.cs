using CampusBook.Entities;
using CampusBook.Facade.Services;
using CampusBook.Framework;
using AppPermissions = CampusBook.Framework.Permissions;

namespace CampusBook.Web.UI.Infrastructure;

public record AdminSearchEntry(
    string Id,
    string Title,
    string Section,
    string Description,
    string[] Keywords,
    string Url,
    string Icon,
    string RequiredPermission);

public record AdminSearchResultItem(
    string Id,
    string Title,
    string Section,
    string Description,
    string Url,
    string Icon,
    double Score);

public static class AdminSearchCatalog
{
    public static IReadOnlyList<AdminSearchEntry> Entries { get; } = new List<AdminSearchEntry>
    {
        new("admin-dashboard", "Admin Dashboard", "Overview",
            "Live KPIs, recent registrations, recent listings, pending reports, and AI Analyst summary.",
            new[] { "dashboard", "home", "overview", "kpi", "summary", "metrics", "admin" },
            "/" + UrlRewrite.Admin.Dashboard, "bi-speedometer2", AppPermissions.Admin.DashboardView),

        new("admin-students", "Students Directory & Account Control", "Students",
            "Search students, verify university ID cards, suspend, ban, block, or reactivate student accounts.",
            new[] { "student", "user", "account", "ban", "block", "suspend", "restrict", "deactivate", "reactivate", "verify", "id card", "member" },
            "/" + UrlRewrite.Admin.Students, "bi-people", AppPermissions.Admin.StudentsView),

        new("admin-students-verify", "Verify Student University ID Cards", "Students",
            "Review uploaded student university ID cards and approve or reject verification status.",
            new[] { "verify", "verification", "id card", "university", "approve", "reject", "pending student" },
            "/" + UrlRewrite.Admin.Students + "?verificationStatus=Pending", "bi-person-check", AppPermissions.Admin.StudentsVerify),

        new("admin-students-suspended", "Suspended & Restricted Accounts", "Students",
            "Inspect suspended or 3-report auto-restricted student accounts and reactivate them.",
            new[] { "suspend", "ban", "block", "restrict", "locked", "inactive", "reactivate", "unban" },
            "/" + UrlRewrite.Admin.Students + "?isActive=false", "bi-person-slash", AppPermissions.Admin.StudentsSuspend),

        new("admin-books", "Book Listings Moderation", "Catalog",
            "Approve, reject, or archive student book listings and inspect moderation history.",
            new[] { "book", "listing", "moderate", "approve", "reject", "archive", "catalog", "textbook", "auction" },
            "/" + UrlRewrite.Admin.Books, "bi-book", AppPermissions.Admin.BooksView),

        new("admin-categories", "Book Categories Management", "Classifications",
            "Create, edit, activate, or deactivate book subject categories.",
            new[] { "category", "categories", "subject", "genre", "classification", "tag" },
            "/" + UrlRewrite.Admin.Categories, "bi-tags", AppPermissions.Admin.CategoriesManage),

        new("admin-departments", "Academic Departments Management", "Classifications",
            "Manage university departments and department codes.",
            new[] { "department", "departments", "faculty", "dept", "cse", "eee", "bba" },
            "/" + UrlRewrite.Admin.Departments, "bi-building", AppPermissions.Admin.CategoriesManage),

        new("admin-courses", "Academic Courses Catalog", "Classifications",
            "Create and manage course codes linked to university departments.",
            new[] { "course", "courses", "class", "subject code", "curriculum" },
            "/" + UrlRewrite.Admin.Courses, "bi-journal-text", AppPermissions.Admin.CategoriesManage),

        new("admin-requests", "Requests & Exchange Trades Monitoring", "Transactions",
            "Monitor sale and exchange requests, inspect offers, and cancel stuck reservations.",
            new[] { "request", "requests", "exchange", "trade", "handover", "cancel", "reservation", "intervention" },
            "/" + UrlRewrite.Admin.Requests, "bi-arrow-left-right", AppPermissions.Admin.RequestsView),

        new("admin-reports", "Reports, Complaints & Flags", "Trust & Safety",
            "Review student abuse reports, assign investigators, and resolve or dismiss flags.",
            new[] { "report", "reports", "complaint", "flag", "abuse", "violation", "moderation" },
            "/" + UrlRewrite.Admin.Reports, "bi-exclamation-triangle", AppPermissions.Admin.ReportsManage),

        new("admin-appeals", "Restricted Account Appeals", "Trust & Safety",
            "Review appeals from 3-report restricted students and approve or reject reactivation.",
            new[] { "appeal", "appeals", "unban", "restore", "restricted", "review request", "unlock" },
            "/" + UrlRewrite.Admin.Appeals, "bi-envelope-exclamation", AppPermissions.Admin.StudentsSuspend),

        new("admin-reviews", "Ratings & Reviews Moderation", "Trust & Safety",
            "Inspect post-exchange ratings and hide or restore inappropriate student feedback.",
            new[] { "review", "reviews", "rating", "feedback", "star", "hide", "restore" },
            "/" + UrlRewrite.Admin.Reviews, "bi-star", AppPermissions.Admin.ReviewsModerate),

        new("admin-analytics", "Analytics, Live Graphs & AI Insights", "Analytics",
            "Real-time revenue charts, book volume, student leaderboard, and Gemini AI Analyst summary.",
            new[] { "analytics", "chart", "graph", "statistics", "stats", "revenue", "leaderboard", "ai", "insight", "trend" },
            "/" + UrlRewrite.Admin.Analytics, "bi-graph-up", AppPermissions.Admin.AnalyticsView),

        new("admin-export-students", "Export Students CSV", "Analytics",
            "Download sanitized student directory data as CSV (excludes passwords and secrets).",
            new[] { "export", "csv", "download", "students export", "report export" },
            "/" + UrlRewrite.Admin.AnalyticsExport + "/students", "bi-file-earmark-spreadsheet", AppPermissions.Admin.AnalyticsView),

        new("admin-export-transactions", "Export Transactions CSV", "Analytics",
            "Download completed sales and exchange transaction records as CSV.",
            new[] { "export", "csv", "download", "transactions export", "sales csv" },
            "/" + UrlRewrite.Admin.AnalyticsExport + "/transactions", "bi-file-earmark-spreadsheet", AppPermissions.Admin.AnalyticsView),

        new("admin-payments", "Payments & SSLCommerz Receipts", "Transactions",
            "Monitor all SSLCommerz payments (bKash, Nagad, Rocket, Card) and view printable receipts.",
            new[] { "payment", "payments", "receipt", "receipts", "sslcommerz", "bkash", "nagad", "rocket", "card", "money", "transaction" },
            "/" + UrlRewrite.Admin.Payments, "bi-credit-card-2-front", AppPermissions.Admin.AnalyticsView),

        new("admin-audit-logs", "Security & Audit Logs", "Security",
            "Inspect the immutable administrative audit trail with filters by action, admin, and date.",
            new[] { "audit", "log", "logs", "security", "trail", "history", "activity" },
            "/" + UrlRewrite.Admin.AuditLogs, "bi-file-earmark-lock", AppPermissions.Admin.AuditLogsView),

        new("admin-permissions", "Permissions & Roles Matrix", "Access Control",
            "Manage granular permissions, custom roles, and assign access by user email.",
            new[] { "permission", "permissions", "role", "roles", "access", "privilege", "policy", "grant", "revoke", "email" },
            "/" + UrlRewrite.Admin.Permissions, "bi-key", AppPermissions.Admin.PermissionsView),

        new("admin-create-role", "Create New Role", "Access Control",
            "Create a custom role with checkbox-selected permissions in Permissions & Roles.",
            new[] { "create role", "new role", "add role", "permission group", "custom role" },
            "/" + UrlRewrite.Admin.Permissions + "#createRoleSection", "bi-plus-circle", AppPermissions.Admin.PermissionsManage),

        new("admin-user-access-list", "User Access Detail List (Edit by Email)", "Access Control",
            "Inspect every user's assigned roles and edit their granted permissions by email.",
            new[] { "user access", "edit access", "assign role", "email permission", "grant access" },
            "/" + UrlRewrite.Admin.Permissions + "#userAccessListSection", "bi-person-gear", AppPermissions.Admin.PermissionsManage)
    };

    public static List<AdminSearchResultItem> ScoreStaticAndPermissions(
        string query,
        IReadOnlySet<string> userPermissions,
        IEnumerable<Permission> allPermissions)
    {
        var results = new List<AdminSearchResultItem>();
        if (string.IsNullOrWhiteSpace(query)) return results;

        var trimmed = query.Trim();
        var canViewPerms = userPermissions.Contains(AppPermissions.Admin.PermissionsView) ||
                           userPermissions.Contains(AppPermissions.Admin.PermissionsManage);

        foreach (var entry in Entries)
        {
            if (!string.IsNullOrEmpty(entry.RequiredPermission) &&
                !userPermissions.Contains(entry.RequiredPermission))
            {
                continue;
            }

            var score = SemanticTextMatcher.Score(trimmed, entry.Title, entry.Keywords, entry.Description);
            if (score > 0.25)
            {
                results.Add(new AdminSearchResultItem(
                    entry.Id,
                    entry.Title,
                    entry.Section,
                    entry.Description,
                    entry.Url,
                    entry.Icon,
                    score));
            }
        }

        if (canViewPerms)
        {
            foreach (var p in allPermissions)
            {
                var exact = string.Equals(p.Name, trimmed, StringComparison.OrdinalIgnoreCase);
                var permKeywords = new List<string> { p.Name, p.Module };
                permKeywords.AddRange(SemanticTextMatcher.Tokenize(p.Name));
                var score = SemanticTextMatcher.Score(trimmed, p.Name, permKeywords, p.Description);
                if (exact) score += 10.0;

                if (score > 0.35)
                {
                    var anchor = "perm-" + p.Name.Replace('.', '-');
                    var desc = string.IsNullOrWhiteSpace(p.Description)
                        ? "Manage in Permissions & Roles (role editor or a user's access)"
                        : $"{p.Description} — manage in Permissions & Roles (role editor or a user's access)";

                    results.Add(new AdminSearchResultItem(
                        "perm-" + p.PermissionId,
                        p.Name,
                        "Permission",
                        desc,
                        "/" + UrlRewrite.Admin.Permissions + "#" + anchor,
                        "bi-key",
                        score));
                }
            }
        }

        return results
            .OrderByDescending(r => r.Score)
            .ThenBy(r => r.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
