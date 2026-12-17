using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using FarmaciaSmart.Web.Helpers;
using FarmaciaSmart.Web.Models.Entities;
using FarmaciaSmart.Web.Services.Interfaces;

namespace FarmaciaSmart.Web.Controllers;

/// <summary>
/// Staff-side queue for customer pre-orders (Shop feature). Fulfilling one is bookkeeping only --
/// it marks the order as picked up. The actual sale/payment/inventory deduction happens through
/// the existing POS screen exactly as it would for any other walk-in customer.
/// </summary>
[Authorize(Roles = $"{ApplicationRoles.OwnerOrSuper},{ApplicationRoles.BranchManager},{ApplicationRoles.Cashier},{ApplicationRoles.InventoryOfficer},{ApplicationRoles.Pharmacist}")]
public class CustomerOrderController(
    ICustomerOrderService customerOrderService,
    FarmaciaSmart.Web.Data.ApplicationDbContext context,
    IAuditLogService auditLogService,
    UserManager<ApplicationUser> userManager) : Controller
{
    public async Task<IActionResult> Index()
    {
        return View(await customerOrderService.GetPendingAsync());
    }

    public async Task<IActionResult> Details(int id)
    {
        var order = await customerOrderService.GetByIdAsync(id);
        return order is null ? NotFound() : View(order);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Fulfill(int id)
    {
        var userId = userManager.GetUserId(User)!;
        var (succeeded, error) = await customerOrderService.FulfillAsync(id, userId);
        if (succeeded)
        {
            await auditLogService.LogAsync("CustomerOrderFulfilled", userId, $"OrderId: {id}");
            TempData["Success"] = "Order marked as fulfilled.";
        }
        else
        {
            TempData["Error"] = error;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id)
    {
        var userId = userManager.GetUserId(User)!;
        var (succeeded, error) = await customerOrderService.CancelAsync(id);
        if (succeeded)
        {
            await auditLogService.LogAsync("CustomerOrderCancelled", userId, $"OrderId: {id}");
            TempData["Success"] = "Order cancelled.";
        }
        else
        {
            TempData["Error"] = error;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> DownloadProofOfPayment(int id)
    {
        var order = await customerOrderService.GetByIdAsync(id);
        if (order is null || string.IsNullOrWhiteSpace(order.ProofOfPaymentStoredPath))
        {
            return NotFound();
        }

        var fullPath = Path.Combine(Directory.GetCurrentDirectory(), "App_Data", "PaymentProofs", Path.GetFileName(order.ProofOfPaymentStoredPath));
        if (!System.IO.File.Exists(fullPath))
        {
            return NotFound();
        }

        return PhysicalFile(fullPath, order.ProofOfPaymentContentType ?? "application/octet-stream", order.ProofOfPaymentFileName ?? "proof");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VerifyPayment(int id, bool approve, string? rejectionReason)
    {
        var order = await customerOrderService.GetByIdAsync(id);
        if (order is null)
        {
            return NotFound();
        }

        var userId = userManager.GetUserId(User)!;
        if (!approve && string.IsNullOrWhiteSpace(rejectionReason))
        {
            TempData["Error"] = "Please provide a rejection reason when rejecting proof of payment.";
            return RedirectToAction(nameof(Details), new { id });
        }

        order.PaymentVerificationStatus = approve ? PaymentVerificationStatus.Verified : PaymentVerificationStatus.Rejected;
        order.PaymentVerifiedByUserId = userId;
        order.PaymentVerifiedAt = DateTime.UtcNow;
        order.PaymentRejectionReason = approve ? null : rejectionReason?.Trim();

        await context.SaveChangesAsync();
        await auditLogService.LogAsync(
            approve ? "PaymentProofVerified" : "PaymentProofRejected",
            userId,
            $"OrderId: {id}" + (approve ? "" : $", Reason: {order.PaymentRejectionReason}"));

        TempData["Success"] = approve ? "Proof of payment verified." : "Proof of payment rejected.";
        return RedirectToAction(nameof(Details), new { id });
    }
}
