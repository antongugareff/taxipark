using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Domain;
using TaxiPark.Core.Security;
using TaxiPark.Infrastructure.Identity;
using TaxiPark.Infrastructure.Persistence;
using TaxiPark.Web.Models;
using TaxiPark.Web.Services;

namespace TaxiPark.Web.Controllers;

[Authorize(Roles = RoleNames.Driver)]
public sealed class DriverController : Controller
{
    private readonly OrderService _orders;
    private readonly DriverService _drivers;
    private readonly DispatchService _dispatch;
    private readonly PayoutService _payouts;
    private readonly TicketService _tickets;
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;

    public DriverController(
        OrderService orders,
        DriverService drivers,
        DispatchService dispatch,
        PayoutService payouts,
        TicketService tickets,
        AppDbContext db,
        UserManager<ApplicationUser> users)
    {
        _orders = orders;
        _drivers = drivers;
        _dispatch = dispatch;
        _payouts = payouts;
        _tickets = tickets;
        _db = db;
        _users = users;
    }

    public async Task<IActionResult> Index()
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        var driver = await _drivers.GetDriverAsync(user.Id);
        var order = await _orders.GetDriverActiveOrderAsync(user.Id);
        var offer = await _dispatch.GetPendingOfferForDriverAsync(user.Id);
        var balance = await _payouts.GetDriverBalanceAsync(user.Id);
        var payouts = await _payouts.GetForDriverAsync(user.Id);
        var charges = driver is null
            ? new List<Charge>()
            : await _db.Charges
                .Include(charge => charge.Order)
                .Include(charge => charge.Ticket)
                .Where(charge => charge.DriverId == driver.Id)
                .OrderByDescending(charge => charge.CreatedAtUtc)
                .Take(30)
                .ToListAsync();

        return View(new DriverDashboardViewModel
        {
            Driver = driver,
            Order = order,
            PendingOffer = offer,
            Balance = balance,
            Payouts = payouts,
            Charges = charges,
            Tickets = await _tickets.GetForUserAsync(user.Id)
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleOnline(bool isOnline)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        try
        {
            await _drivers.SetOnlineAsync(user.Id, isOnline);
            TempData["Success"] = isOnline ? "Вы вышли на линию." : "Вы ушли с линии.";
        }
        catch (InvalidOperationException exception)
        {
            TempData["Error"] = exception.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AcceptOffer(Guid offerId)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        try
        {
            await _dispatch.AcceptOfferAsync(offerId, user.Id);
            TempData["Success"] = "Заказ принят.";
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException)
        {
            TempData["Error"] = exception.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeclineOffer(Guid offerId)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        try
        {
            await _dispatch.DeclineOfferAsync(offerId, user.Id);
            TempData["Success"] = "Вы отказались от заказа.";
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException)
        {
            TempData["Error"] = exception.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> EnRoute(Guid id) => RunOrderActionAsync(id, (userId) => _orders.MarkEnRouteAsync(id, userId));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Arrived(Guid id) => RunOrderActionAsync(id, (userId) => _orders.MarkArrivedAsync(id, userId));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> StartTrip(Guid id) => RunOrderActionAsync(id, (userId) => _orders.StartTripAsync(id, userId));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> CompleteTrip(Guid id) => RunOrderActionAsync(id, (userId) => _orders.CompleteTripAsync(id, userId));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelOrder(Guid id)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        try
        {
            await _orders.CancelByDriverAsync(id, user.Id);
            TempData["Success"] = "Заказ отменён.";
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException)
        {
            TempData["Error"] = exception.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestPayout(PayoutRequestViewModel model)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        try
        {
            var payout = await _payouts.RequestAsync(user.Id, model.Amount, model.Method, model.Destination);
            TempData[payout.Status == PayoutStatus.Paid ? "Success" : "Error"] =
                payout.Status == PayoutStatus.Paid
                    ? "Выплата отправлена."
                    : payout.FailureReason ?? "Выплата не выполнена.";
        }
        catch (InvalidOperationException exception)
        {
            TempData["Error"] = exception.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> RunOrderActionAsync(Guid orderId, Func<Guid, Task> action)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        try
        {
            await action(user.Id);
            TempData["Success"] = "Статус заказа обновлён.";
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException)
        {
            TempData["Error"] = exception.Message;
        }

        return RedirectToAction(nameof(Index));
    }
}
