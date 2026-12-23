using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Domain;
using TaxiPark.Core.Security;
using TaxiPark.Infrastructure.Identity;
using TaxiPark.Infrastructure.Persistence;
using TaxiPark.Web.Services;

namespace TaxiPark.Web.Controllers;

public sealed class PaymentsController : Controller
{
    private readonly PaymentService _payments;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IConfiguration _configuration;
    private readonly AppDbContext _db;

    public PaymentsController(
        PaymentService payments,
        UserManager<ApplicationUser> users,
        IConfiguration configuration,
        AppDbContext db)
    {
        _payments = payments;
        _users = users;
        _configuration = configuration;
        _db = db;
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Return(Guid? orderId, string? paymentId)
    {
        Payment? payment = null;
        if (!string.IsNullOrWhiteSpace(paymentId) &&
            Guid.TryParse(paymentId, out var parsedPaymentId))
        {
            payment = await _payments.GetByIdAsync(parsedPaymentId);
        }
        else if (orderId is not null)
        {
            payment = await _payments.GetLatestPaymentAsync(orderId.Value);
        }

        if (payment is null)
        {
            return NotFound();
        }

        if (payment.Status == PaymentStatus.Pending)
        {
            try
            {
                await _payments.CompletePaymentAsync(payment.Id);
            }
            catch (InvalidOperationException exception)
            {
                TempData["Error"] = exception.Message;
            }
        }

        if (User.Identity?.IsAuthenticated == true && User.IsInRole(RoleNames.Customer))
        {
            var user = await _users.GetUserAsync(User);
            if (user is not null && payment.Order.CustomerUserId == user.Id)
            {
                return RedirectToAction("Index", "Customer");
            }
        }

        return RedirectToAction("Index", "Home");
    }

    [HttpPost]
    [AllowAnonymous]
    public async Task<IActionResult> Webhook()
    {
        var expected = _configuration["Bank:WebhookSecret"];
        if (!string.IsNullOrWhiteSpace(expected) &&
            !string.Equals(Request.Headers["X-Bank-Webhook-Secret"], expected, StringComparison.Ordinal))
        {
            return Unauthorized();
        }

        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync();
        if (string.IsNullOrWhiteSpace(body))
        {
            return BadRequest();
        }

        using var document = JsonDocument.Parse(body);
        var eventId = document.RootElement.TryGetProperty("eventId", out var eventProperty)
            ? eventProperty.GetString()
            : null;
        var paymentId = document.RootElement.TryGetProperty("paymentId", out var paymentProperty)
            ? paymentProperty.GetString()
            : null;
        var status = document.RootElement.TryGetProperty("status", out var statusProperty)
            ? statusProperty.GetString()
            : null;

        if (string.IsNullOrWhiteSpace(eventId))
        {
            return BadRequest(new { error = "eventId is required" });
        }

        if (await _db.ProviderEvents.AnyAsync(item => item.Id == eventId))
        {
            return Ok();
        }

        var providerEvent = new ProviderEvent
        {
            Id = eventId,
            EventType = status ?? "unknown",
            PaymentProviderId = paymentId,
            PayloadJson = body
        };

        try
        {
            if (!string.IsNullOrWhiteSpace(paymentId) &&
                string.Equals(status, "Authorized", StringComparison.OrdinalIgnoreCase))
            {
                await _payments.CompletePaymentByProviderIdAsync(paymentId);
            }

            providerEvent.ProcessedAtUtc = DateTimeOffset.UtcNow;
            _db.ProviderEvents.Add(providerEvent);
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // A duplicate webhook can race with the first delivery; the event id
            // is the idempotency key, so the duplicate is harmless.
            _db.Entry(providerEvent).State = EntityState.Detached;
        }

        return Ok();
    }
}
