using System.Security.Claims;
using CampusBook.Entities;
using CampusBook.Facade.Interface;
using CampusBook.Facade.ViewModels.Admin;
using CampusBook.Framework;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusBook.Web.UI.Controllers;

[Authorize]
public class ReportsController : Controller
{
    private readonly IAdminFacade _adminFacade;

    public ReportsController(IAdminFacade adminFacade)
    {
        _adminFacade = adminFacade;
    }

    private int GetCurrentUserId()
    {
        var idClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(idClaim, out var id) ? id : 0;
    }

    [HttpGet]
    [Route(UrlRewrite.Reports.Create)]
    public async Task<IActionResult> Create(ReportTargetType? targetType = null, int? targetId = null, string? targetTitle = null, string? returnUrl = null)
    {
        var userId = GetCurrentUserId();
        var resolvedType = targetType ?? ReportTargetType.User;
        var resolvedId = targetId ?? 0;

        var model = new CreateReportViewModel
        {
            TargetType = resolvedType,
            TargetId = resolvedId,
            TargetTitle = resolvedId > 0 ? (targetTitle ?? $"User #{resolvedId}") : string.Empty,
            ReturnUrl = returnUrl,
            AvailableUsers = resolvedId <= 0 ? await _adminFacade.GetReportableUsersAsync(userId) : new List<ReportableUserOption>()
        };

        return View(model);
    }

    [HttpPost]
    [Route(UrlRewrite.Reports.Create)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateReportViewModel model)
    {
        var userId = GetCurrentUserId();

        if (model.TargetId <= 0)
        {
            ModelState.AddModelError(nameof(model.TargetId), "Please select the user you want to report.");
        }

        if (!ModelState.IsValid)
        {
            if (model.TargetId <= 0 || string.IsNullOrWhiteSpace(model.TargetTitle))
            {
                model.AvailableUsers = await _adminFacade.GetReportableUsersAsync(userId);
            }
            return View(model);
        }

        var result = await _adminFacade.SubmitReportAsync(userId, model);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage ?? "Could not submit report.");
            if (string.IsNullOrWhiteSpace(model.TargetTitle))
            {
                model.AvailableUsers = await _adminFacade.GetReportableUsersAsync(userId);
            }
            return View(model);
        }

        TempData["SuccessMessage"] = "Your report has been submitted for moderation review. The reported user has been notified.";

        if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
        {
            return Redirect(model.ReturnUrl);
        }

        return RedirectToAction("Index", "Dashboard");
    }
}
