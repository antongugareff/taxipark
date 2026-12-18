using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TaxiPark.Core.Security;
using TaxiPark.Infrastructure.Identity;
using TaxiPark.Web.Models;
using TaxiPark.Web.Services;

namespace TaxiPark.Web.Controllers;

[Authorize(Roles = RoleNames.Dispatcher)]
public sealed class DispatcherController : Controller
{
    private readonly OrderService _orders;
    private readonly TrackingService _tracking;
    private readonly UserManager<ApplicationUser> _users;

    public DispatcherController(
        OrderService orders,
        TrackingService tracking,
        UserManager<ApplicationUser> users)
    {
        _orders = orders;
        _tracking = tracking;
        _users = users;
    }

    public async Task<IActionResult> Index()
    {
        var orders = await _orders.GetActiveOrdersAsync();
        return View(orders);
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var order = await _orders.GetOrderAsync(id);
        if (order is null)
        {
            return NotFound();
        }

        if (order.AssignedDriver is not null)
        {
            var driverUser = await _users.FindByIdAsync(order.AssignedDriver.UserId.ToString());
            ViewBag.DriverName = driverUser?.FullName;
        }

        ViewBag.DriverPosition = order.AssignedDriver is null
            ? null
            : await _tracking.GetOrderDriverPositionAsync(id);

        var drivers = await _orders.GetNearestDriversAsync(id);
        return View(new DispatcherOrderDetailsViewModel
        {
            Order = order,
            Drivers = drivers
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Assign(Guid id, Guid driverId)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        try
        {
            await _orders.AssignDriverAsync(id, driverId, user.Id);
            TempData["Success"] = "Водитель назначен.";
        }
        catch (InvalidOperationException exception)
        {
            TempData["Error"] = exception.Message;
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var tariffs = await _orders.GetActiveTariffsAsync();
        return View(new DispatcherCreateOrderViewModel
        {
            Tariffs = tariffs,
            TariffId = tariffs.FirstOrDefault()?.Id ?? Guid.Empty
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(DispatcherCreateOrderViewModel model)
    {
        model.Tariffs = await _orders.GetActiveTariffsAsync();

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        try
        {
            var order = await _orders.CreateOrderAsync(new CreateOrderCommand(
                CreatedByUserId: user.Id,
                CustomerUserId: null,
                CustomerName: model.CustomerName,
                CustomerPhone: model.CustomerPhone,
                TariffId: model.TariffId,
                PickupLatitude: model.PickupLatitude,
                PickupLongitude: model.PickupLongitude,
                PickupAddress: model.PickupAddress,
                DropoffLatitude: model.DropoffLatitude,
                DropoffLongitude: model.DropoffLongitude,
                DropoffAddress: model.DropoffAddress));

            return RedirectToAction(nameof(Details), new { id = order.Id });
        }
        catch (InvalidOperationException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(model);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        try
        {
            await _orders.CancelOrderAsync(id, user.Id, allowAnyBeforeStart: true, "Отменено диспетчером");
            TempData["Success"] = "Заказ отменён.";
        }
        catch (InvalidOperationException exception)
        {
            TempData["Error"] = exception.Message;
        }

        return RedirectToAction(nameof(Details), new { id });
    }
}
