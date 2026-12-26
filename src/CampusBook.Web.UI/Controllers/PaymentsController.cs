using System.Security.Claims;
using CampusBook.Entities;
using CampusBook.Facade.Interface;
using CampusBook.Facade.ViewModels.Payments;
using CampusBook.Framework;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusBook.Web.UI.Controllers;

public class PaymentsController : Controller
{
    private readonly IPaymentFacade _paymentFacade;
    private readonly ILogger<PaymentsController> _logger;

    public PaymentsController(IPaymentFacade paymentFacade, ILogger<PaymentsController> logger)
    {
        _paymentFacade = paymentFacade;
        _logger = logger;
    }

    private int GetCurrentUserId()
    {
        var idClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(idClaim, out var id) ? id : 0;
    }

    private string GetBaseUrl() => $"{Request.Scheme}://{Request.Host}";

    [HttpGet]
    [Route(UrlRewrite.Payments.MyTransactions)]
    [Authorize]
    public async Task<IActionResult> Index()
    {
        var userId = GetCurrentUserId();
        var model = await _paymentFacade.GetUserPaymentsAsync(userId);
        return View(model);
    }

    [HttpPost]
    [Route(UrlRewrite.Payments.CheckoutBook)]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckoutBook(int bookId)
    {
        var userId = GetCurrentUserId();
        var result = await _paymentFacade.InitiateBookPaymentAsync(bookId, userId, GetBaseUrl());
        if (!result.Success || string.IsNullOrWhiteSpace(result.Data))
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? "Could not start payment checkout.";
            return RedirectToAction("Details", "Books", new { id = bookId });
        }

        return Redirect(result.Data);
    }

    [HttpPost]
    [Route(UrlRewrite.Payments.CheckoutRequest)]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckoutRequest(int requestId)
    {
        var userId = GetCurrentUserId();
        var result = await _paymentFacade.InitiateRequestPaymentAsync(requestId, userId, GetBaseUrl());
        if (!result.Success || string.IsNullOrWhiteSpace(result.Data))
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? "Could not start payment checkout.";
            return RedirectToAction("Details", "Requests", new { id = requestId });
        }

        return Redirect(result.Data);
    }

    [HttpGet]
    [Route(UrlRewrite.Payments.DemoGateway)]
    [Authorize]
    public async Task<IActionResult> DemoGateway(string tranId)
    {
        var userId = GetCurrentUserId();
        var model = await _paymentFacade.GetDemoGatewayModelAsync(tranId, userId);
        if (model == null)
        {
            TempData["ErrorMessage"] = "Payment session not found or already completed.";
            return RedirectToAction(nameof(Index));
        }

        return View(model);
    }

    // SSLCommerz Success Callback (accepts both external SSLCommerz Sandbox POST and built-in Demo Checkout POST)
    [HttpPost]
    [Route(UrlRewrite.Payments.Success)]
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> SslCommerzSuccess(
        [FromForm] string? tran_id,
        [FromForm] string? val_id,
        [FromForm] string? card_type,
        [FromForm] string? bank_tran_id,
        [FromForm] string? payment_method)
    {
        if (string.IsNullOrWhiteSpace(tran_id))
        {
            TempData["ErrorMessage"] = "Invalid payment callback: missing transaction ID.";
            return RedirectToAction(nameof(Index));
        }

        var result = await _paymentFacade.CompletePaymentSuccessAsync(tran_id, val_id, payment_method, card_type, bank_tran_id);
        if (!result.Success || result.Data == null)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? "Payment verification failed.";
            return RedirectToAction(nameof(Index));
        }

        TempData["SuccessMessage"] = $"Payment of ৳{result.Data.Amount:N0} succeeded! Your official receipt is ready below.";
        return RedirectToAction(nameof(Receipt), new { id = result.Data.PaymentId });
    }

    [HttpPost]
    [Route(UrlRewrite.Payments.Fail)]
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> SslCommerzFail([FromForm] string? tran_id)
    {
        if (!string.IsNullOrWhiteSpace(tran_id))
        {
            await _paymentFacade.MarkPaymentFailedOrCancelledAsync(tran_id, PaymentStatus.Failed);
        }

        TempData["ErrorMessage"] = "Payment failed at SSLCommerz gateway. No charges were completed — please try again.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Route(UrlRewrite.Payments.Cancel)]
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> SslCommerzCancel([FromForm] string? tran_id)
    {
        if (!string.IsNullOrWhiteSpace(tran_id))
        {
            await _paymentFacade.MarkPaymentFailedOrCancelledAsync(tran_id, PaymentStatus.Cancelled);
        }

        TempData["ErrorMessage"] = "Payment was cancelled.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    [Route(UrlRewrite.Payments.Receipt)]
    [Authorize]
    public async Task<IActionResult> Receipt(int id)
    {
        var userId = GetCurrentUserId();
        var isAdmin = User.IsInRole("Admin");
        var transaction = await _paymentFacade.GetReceiptAsync(id, userId, isAdmin);
        if (transaction == null)
        {
            TempData["ErrorMessage"] = "Transaction receipt not found or you are not authorized to view it.";
            return RedirectToAction(nameof(Index));
        }

        return View(new PaymentReceiptViewModel
        {
            Transaction = transaction,
            IsAdminView = false
        });
    }
}
