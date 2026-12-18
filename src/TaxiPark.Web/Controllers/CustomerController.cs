using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TaxiPark.Core.Security;
using TaxiPark.Infrastructure.Identity;
using TaxiPark.Web.Models;
using TaxiPark.Web.Services;

namespace TaxiPark.Web.Controllers;

[Authorize(Roles = RoleNames.Customer)]
public sealed class CustomerController : Controller
{
    private readonly OrderService _orders;
    private readonly TrackingService _tracking;
    private readonly UserManager<ApplicationUser> _users;

    public CustomerController(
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
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        var orders = await _orders.GetCustomerOrdersAsync(user.Id);
        return View(orders);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var tariffs = await _orders.GetActiveTariffsAsync();
        return View(new CreateOrderViewModel
        {
            Tariffs = tariffs,
            TariffId = tariffs.FirstOrDefault()?.Id ?? Guid.Empty
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateOrderViewModel model)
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
                CustomerUserId: user.Id,
                CustomerName: user.FullName,
                CustomerPhone: user.PhoneNumber,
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

    public async Task<IActionResult> Details(Guid id)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        var order = await _orders.GetOrderAsync(id);
        if (order is null || order.CustomerUserId != user.Id)
        {
            return NotFound();
        }

        if (order.AssignedDriver is not null)
        {
            var driverUser = await _users.FindByIdAsync(order.AssignedDriver.UserId.ToString());
            ViewBag.DriverName = driverUser?.FullName;
            ViewBag.DriverPosition = await _tracking.GetOrderDriverPositionAsync(id);
        }

        return View(order);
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
            await _orders.CancelOrderAsync(id, user.Id, allowAnyBeforeStart: false, "Отменено клиентом");
            TempData["Success"] = "Заказ отменён.";
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException)
        {
            TempData["Error"] = exception.Message;
        }

        return RedirectToAction(nameof(Details), new { id });
    }
}
