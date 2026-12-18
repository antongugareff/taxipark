using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TaxiPark.Core.Security;
using TaxiPark.Infrastructure.Identity;
using TaxiPark.Web.Models;
using TaxiPark.Web.Services;

namespace TaxiPark.Web.Controllers;

[Authorize(Roles = RoleNames.Driver)]
public sealed class DriverController : Controller
{
    private readonly OrderService _orders;
    private readonly DriverService _drivers;
    private readonly UserManager<ApplicationUser> _users;

    public DriverController(
        OrderService orders,
        DriverService drivers,
        UserManager<ApplicationUser> users)
    {
        _orders = orders;
        _drivers = drivers;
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

        return View(new DriverDashboardViewModel
        {
            Driver = driver,
            Order = order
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
