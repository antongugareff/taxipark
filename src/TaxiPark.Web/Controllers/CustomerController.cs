using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TaxiPark.Core.Domain;
using TaxiPark.Core.Security;
using TaxiPark.Infrastructure.Identity;
using TaxiPark.Web.Helpers;
using TaxiPark.Web.Models;
using TaxiPark.Web.Services;

namespace TaxiPark.Web.Controllers;

[Authorize(Roles = RoleNames.Customer)]
public sealed class CustomerController : Controller
{
    private readonly OrderService _orders;
    private readonly PaymentService _payments;
    private readonly TrackingService _tracking;
    private readonly DriverService _drivers;
    private readonly CustomerOrderPresentationService _presentation;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IConfiguration _configuration;

    public CustomerController(
        OrderService orders,
        PaymentService payments,
        TrackingService tracking,
        DriverService drivers,
        CustomerOrderPresentationService presentation,
        UserManager<ApplicationUser> users,
        IConfiguration configuration)
    {
        _orders = orders;
        _payments = payments;
        _tracking = tracking;
        _drivers = drivers;
        _presentation = presentation;
        _users = users;
        _configuration = configuration;
    }

    public async Task<IActionResult> Index()
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        var active = await _orders.GetActiveCustomerOrderAsync(user.Id);
        var last = active is null
            ? await _orders.GetLastTerminalOrderAsync(user.Id, DateTimeOffset.UtcNow)
            : null;

        return View(new CustomerDashboardViewModel
        {
            ActiveOrder = active is null ? null : await _presentation.BuildAsync(active),
            LastOrder = last is null ? null : await _presentation.BuildAsync(last),
            ActiveDriverPosition = active is null ? null : await _tracking.GetOrderDriverPositionAsync(active.Id),
            CardMask = user.BankCardMask,
            HasOnlineDrivers = await _drivers.HasAnyOnlineDriverAsync()
        });
    }

    [HttpGet]
    public async Task<IActionResult> ActiveSheet()
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var active = await _orders.GetActiveCustomerOrderAsync(user.Id);
        if (active is null)
        {
            return NoContent();
        }

        return PartialView("_ActiveOrderSheet", new CustomerDashboardViewModel
        {
            ActiveOrder = await _presentation.BuildAsync(active),
            ActiveDriverPosition = await _tracking.GetOrderDriverPositionAsync(active.Id),
            HasOnlineDrivers = await _drivers.HasAnyOnlineDriverAsync()
        });
    }

    public async Task<IActionResult> History()
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        var orders = await _orders.GetCustomerOrdersAsync(user.Id);
        return View(new CustomerHistoryViewModel
        {
            Orders = await _presentation.BuildManyAsync(orders)
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Rate(Guid id, int rating, string? returnUrl)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        try
        {
            await _orders.RateAsync(id, user.Id, rating);
            TempData["Success"] = "Спасибо за оценку!";
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException)
        {
            TempData["Error"] = exception.Message;
        }

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Create(Guid? repeatOrderId)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        if (await _orders.GetActiveCustomerOrderAsync(user.Id) is not null)
        {
            return RedirectToAction(nameof(Index));
        }

        var tariffs = await _orders.GetActiveTariffsAsync();
        var model = new CreateOrderViewModel
        {
            Tariffs = tariffs,
            TariffId = tariffs.FirstOrDefault()?.Id ?? Guid.Empty,
            HasOnlineDrivers = await _drivers.HasAnyOnlineDriverAsync()
        };

        if (repeatOrderId is not null)
        {
            var original = await _orders.GetOrderAsync(repeatOrderId.Value);
            if (original is not null &&
                original.CustomerUserId == user.Id &&
                CustomerOrderPresentationService.IsRepeatable(original))
            {
                model.PickupAddress = original.PickupAddress.ToShortAddress();
                model.PickupLatitude = original.PickupLatitude;
                model.PickupLongitude = original.PickupLongitude;
                model.DropoffAddress = original.DropoffAddress.ToShortAddress();
                model.DropoffLatitude = original.DropoffLatitude;
                model.DropoffLongitude = original.DropoffLongitude;
                model.Comment = original.Comment;
            }
        }

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateOrderViewModel model)
    {
        model.Tariffs = await _orders.GetActiveTariffsAsync();
        var hasDrivers = await _drivers.HasAnyOnlineDriverAsync();
        model.HasOnlineDrivers = hasDrivers;
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        if (!hasDrivers && !model.WaitForDrivers)
        {
            model.NoDriversWarning = true;
            return View(model);
        }

        try
        {
            var order = await _orders.CreateOrderAsync(new CreateOrderCommand(
                CustomerUserId: user.Id,
                CustomerName: user.FullName,
                CustomerPhone: user.PhoneNumber ?? string.Empty,
                TariffId: model.TariffId,
                PickupLatitude: model.PickupLatitude,
                PickupLongitude: model.PickupLongitude,
                PickupAddress: model.PickupAddress,
                DropoffLatitude: model.DropoffLatitude,
                DropoffLongitude: model.DropoffLongitude,
                DropoffAddress: model.DropoffAddress,
                Comment: model.Comment,
                BoostAmount: model.BoostAmount));

            var returnUrl = BuildPublicUrl(nameof(PaymentsController.Return), "Payments", new { orderId = order.Id })!;
            var webhookUrl = BuildPublicUrl(nameof(PaymentsController.Webhook), "Payments");
            var checkout = await _payments.CreateCheckoutAsync(
                order,
                PaymentPurpose.Order,
                order.TotalPrice,
                returnUrl,
                webhookUrl);

            return Redirect(checkout.PayUrl);
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException)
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

        var card = await _presentation.BuildAsync(order);
        ViewBag.DriverName = card.DriverName;
        ViewBag.DriverPhone = card.DriverPhone;
        ViewBag.DriverRating = card.DriverRating;
        ViewBag.StatusText = card.StatusText;
        ViewBag.DriverPosition = await _tracking.GetOrderDriverPositionAsync(id);

        ViewBag.CardMask = user.BankCardMask;
        ViewBag.HasOnlineDrivers = await _drivers.HasAnyOnlineDriverAsync();
        ViewBag.BoostMax = FinancialRules.CalculateBoostMax(order.BasePrice, order.BoostStep, order.BoostMaxPercent);
        ViewBag.BoostStep = order.BoostStep;
        return View(order);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Pay(Guid id)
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

        if (order.Status != OrderStatus.AwaitingPayment)
        {
            return RedirectToAction(nameof(Index));
        }

        var pending = await _payments.GetPendingOrderPaymentAsync(id);
        if (pending?.PayUrl is not null)
        {
            return Redirect(pending.PayUrl);
        }

        try
        {
            var returnUrl = BuildPublicUrl(nameof(PaymentsController.Return), "Payments", new { orderId = order.Id })!;
            var webhookUrl = BuildPublicUrl(nameof(PaymentsController.Webhook), "Payments");
            var checkout = await _payments.CreateCheckoutAsync(
                order,
                PaymentPurpose.Order,
                order.TotalPrice,
                returnUrl,
                webhookUrl);
            return Redirect(checkout.PayUrl);
        }
        catch (InvalidOperationException exception)
        {
            TempData["Error"] = exception.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Boost(Guid id, decimal increment)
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

        try
        {
            var returnUrl = BuildPublicUrl(nameof(PaymentsController.Return), "Payments", new { orderId = order.Id })!;
            var webhookUrl = BuildPublicUrl(nameof(PaymentsController.Webhook), "Payments");
            var checkout = await _orders.CreateBoostCheckoutAsync(order.Id, user.Id, increment, returnUrl, webhookUrl);
            return Redirect(checkout.PayUrl);
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException)
        {
            TempData["Error"] = exception.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateComment(Guid id, string? comment)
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

        if (order.Status is not (OrderStatus.AwaitingPayment or OrderStatus.Searching))
        {
            TempData["Error"] = "Комментарий можно менять только до принятия заказа водителем.";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (comment is { Length: > 200 })
        {
            TempData["Error"] = "Комментарий не должен быть длиннее 200 символов.";
            return RedirectToAction(nameof(Details), new { id });
        }

        order.Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
        // The order entity is tracked by the same scoped DbContext.
        await _orders.SaveCommentAsync(order);
        TempData["Success"] = "Комментарий обновлён.";
        return RedirectToAction(nameof(Details), new { id });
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
            await _orders.CancelByCustomerAsync(id, user.Id);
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
    public async Task<IActionResult> Tip(Guid id, decimal amount)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        try
        {
            await _orders.AddTipAsync(id, user.Id, amount);
            TempData["Success"] = "Чаевые отправлены водителю.";
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException)
        {
            TempData["Error"] = exception.Message;
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    private string? BuildPublicUrl(string action, string controller, object? values = null)
    {
        var path = Url.Action(action, controller, values);
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var publicBase = _configuration["App:PublicBaseUrl"];
        if (!string.IsNullOrWhiteSpace(publicBase))
        {
            return publicBase.TrimEnd('/') + path;
        }

        return $"{Request.Scheme}://{Request.Host}{path}";
    }

}
