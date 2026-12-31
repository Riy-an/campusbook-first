using System.Security.Claims;
using System.Text.Json;
using CampusBook.Facade.Interface;
using CampusBook.Facade.Services;
using CampusBook.Facade.ViewModels.Ai;
using CampusBook.Framework;
using CampusBook.Web.UI.Authorization;
using CampusBook.Web.UI.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using AppPermissions = CampusBook.Framework.Permissions;

namespace CampusBook.Web.UI.Controllers;

public class AiController : Controller
{
    private readonly IAiAssistantFacade _aiFacade;
    private readonly IGeminiClient _geminiClient;
    private readonly IPermissionService _permissionService;
    private readonly IAdminFacade _adminFacade;

    public AiController(
        IAiAssistantFacade aiFacade,
        IGeminiClient geminiClient,
        IPermissionService permissionService,
        IAdminFacade adminFacade)
    {
        _aiFacade = aiFacade;
        _geminiClient = geminiClient;
        _permissionService = permissionService;
        _adminFacade = adminFacade;
    }

    private int GetCurrentUserId()
    {
        var idClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(idClaim, out var id) ? id : 0;
    }

    [HttpPost]
    [Route(UrlRewrite.Ai.BookAssistant)]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> BookAssistant([FromBody] BookAssistantRequest? req, CancellationToken ct)
    {
        if (req == null || !ModelState.IsValid)
        {
            return BadRequest(new { error = "Please enter a valid book search query (max 500 characters)." });
        }

        var response = await _aiFacade.AskBookAssistantAsync(req.Message, ct);
        return Json(response);
    }

    [HttpPost]
    [Route(UrlRewrite.Ai.SuggestClassification)]
    [HasPermission(AppPermissions.Books.Create)]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> SuggestClassification([FromBody] ClassificationRequest? req, CancellationToken ct)
    {
        if (req == null || !ModelState.IsValid)
        {
            return BadRequest(new { error = "Invalid classification request." });
        }

        var suggestion = await _aiFacade.SuggestClassificationAsync(req, ct);
        return Json(suggestion);
    }

    [HttpGet]
    [Route(UrlRewrite.Ai.AdminInsights)]
    [HasPermission(AppPermissions.Admin.AnalyticsView)]
    public async Task<IActionResult> AdminInsights(CancellationToken ct)
    {
        var model = await _aiFacade.GetAdminInsightsAsync(forceRefresh: false, ct: ct);
        return PartialView("~/Views/Admin/_AiInsightsCard.cshtml", model);
    }

    [HttpPost]
    [Route(UrlRewrite.Ai.AdminInsightsRefresh)]
    [HasPermission(AppPermissions.Admin.AnalyticsView)]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> AdminInsightsRefresh(CancellationToken ct)
    {
        var model = await _aiFacade.GetAdminInsightsAsync(forceRefresh: true, ct: ct);
        return PartialView("~/Views/Admin/_AiInsightsCard.cshtml", model);
    }

    [HttpGet]
    [Route(UrlRewrite.Ai.AdminSearch)]
    [HasPermission(AppPermissions.Admin.DashboardView)]
    public async Task<IActionResult> AdminSearch(string? q, bool ai = false, CancellationToken ct = default)
    {
        var query = (q ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(query) || query.Length > 100)
        {
            return Json(Array.Empty<object>());
        }

        var userId = GetCurrentUserId();
        var userPerms = await _permissionService.GetUserPermissionsAsync(userId);
        var allPerms = await _permissionService.GetAllPermissionsAsync();

        var ranked = AdminSearchCatalog.ScoreStaticAndPermissions(query, userPerms, allPerms);
        var bestStaticScore = ranked.Count > 0 ? ranked[0].Score : 0;

        // Live entity hits (Students & Books) for queries >= 3 chars
        if (query.Length >= 3)
        {
            if (userPerms.Contains(AppPermissions.Admin.StudentsView))
            {
                var students = await _adminFacade.GetStudentsPagedAsync(query, null, null, null, 1, 3);
                foreach (var s in students.Students)
                {
                    ranked.Add(new AdminSearchResultItem(
                        $"student-{s.UserId}",
                        $"Student: {s.FullName} ({s.Email})",
                        "Student",
                        $"ID: {s.StudentId} • {(s.IsActive ? "Active" : "Suspended")}",
                        "/" + UrlRewrite.Admin.StudentDetails.Replace("{id}", s.UserId.ToString()),
                        "bi-person",
                        1.4));
                }
            }

            if (userPerms.Contains(AppPermissions.Admin.BooksView))
            {
                var books = await _adminFacade.GetBooksPagedAsync(query, null, null, 1, 3);
                foreach (var b in books.Books)
                {
                    ranked.Add(new AdminSearchResultItem(
                        $"book-{b.BookId}",
                        $"Book: {b.Title}",
                        "Book Listing",
                        $"by {b.Author} • {b.Status}",
                        "/" + UrlRewrite.Admin.BookDetails.Replace("{id}", b.BookId.ToString()),
                        "bi-book",
                        1.35));
                }
            }
        }

        // Optional AI suggestion when requested and local score is weak
        var aiPrepended = new List<AdminSearchResultItem>();
        if (ai && _geminiClient.IsConfigured && bestStaticScore < 1.0)
        {
            var permittedEntries = AdminSearchCatalog.Entries
                .Where(e => string.IsNullOrEmpty(e.RequiredPermission) || userPerms.Contains(e.RequiredPermission))
                .ToList();

            var catalogLines = string.Join("\n", permittedEntries.Select(e =>
                $"{e.Id}|{e.Title}|{string.Join(",", e.Keywords.Take(6))}"));

            var sysPrompt = "You map an administrator's natural-language query to the top 1 to 3 most relevant admin pages from the provided catalog. " +
                            "Return ONLY valid JSON: {\"ids\":[string]}. Choose ONLY valid IDs from the list.";
            var raw = await _geminiClient.GenerateAsync(sysPrompt, $"Query: {query}\nCatalog:\n{catalogLines}", jsonResponse: true, temperature: 0.1f, ct: ct);
            var parsed = AiJson.TryParseJson<AiSearchIdsDto>(raw);
            if (parsed?.Ids != null)
            {
                var byId = permittedEntries.ToDictionary(e => e.Id, StringComparer.OrdinalIgnoreCase);
                foreach (var id in parsed.Ids.Take(3))
                {
                    if (!string.IsNullOrWhiteSpace(id) && byId.TryGetValue(id.Trim(), out var match))
                    {
                        aiPrepended.Add(new AdminSearchResultItem(
                            "ai-" + match.Id,
                            match.Title,
                            "AI suggestion",
                            match.Description,
                            match.Url,
                            "bi-stars",
                            20.0));
                    }
                }
            }
        }

        var combined = aiPrepended
            .Concat(ranked.OrderByDescending(r => r.Score))
            .GroupBy(r => r.Url, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .Take(10)
            .Select(r => new
            {
                title = r.Title,
                section = r.Section,
                description = r.Description,
                url = r.Url,
                icon = r.Icon
            })
            .ToList();

        return Json(combined);
    }

    private sealed class AiSearchIdsDto
    {
        public List<string>? Ids { get; set; }
    }
}
