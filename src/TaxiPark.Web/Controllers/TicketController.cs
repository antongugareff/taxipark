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

[Authorize(Roles = $"{RoleNames.Customer},{RoleNames.Driver}")]
public sealed class TicketController : Controller
{
    private readonly AppDbContext _db;
    private readonly TicketService _tickets;
    private readonly UserManager<ApplicationUser> _users;

    public TicketController(AppDbContext db, TicketService tickets, UserManager<ApplicationUser> users)
    {
        _db = db;
        _tickets = tickets;
        _users = users;
    }

    public async Task<IActionResult> Index()
    {
        var user = await _users.GetUserAsync(User);
        return user is null ? Challenge() : View(await _tickets.GetForUserAsync(user.Id));
    }

    [HttpGet]
    public async Task<IActionResult> Create(Guid? chargeId, Guid? orderId)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        var model = new TicketCreateViewModel { OrderId = orderId, ChargeId = chargeId };
        if (orderId is not null && chargeId is null)
        {
            var order = await _db.Orders
                .Include(item => item.AssignedDriver)
                .FirstOrDefaultAsync(item => item.Id == orderId);
            if (order is null ||
                (order.CustomerUserId != user.Id && order.AssignedDriver?.UserId != user.Id))
            {
                return NotFound();
            }
        }

        if (chargeId is not null)
        {
            var charge = await _db.Charges
                .Include(item => item.Order)
                .FirstOrDefaultAsync(item => item.Id == chargeId);
            if (charge is null || charge.PayerUserId != user.Id)
            {
                return NotFound();
            }

            model.OrderId = charge.OrderId;
            model.Type = charge.Type switch
            {
                ChargeType.CustomerWaitFee => TicketType.WaitFeeAppeal,
                ChargeType.CustomerLateCancelFee => TicketType.LateCancelAppeal,
                ChargeType.CustomerServiceCharge => TicketType.ServiceAppeal,
                _ => TicketType.FineAppeal
            };
            model.Subject = "Оспаривание удержания";
        }

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(TicketCreateViewModel model)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        try
        {
            var ticket = await _tickets.CreateAsync(
                user.Id,
                model.Type,
                model.OrderId,
                model.ChargeId,
                model.Subject,
                model.Description);
            return RedirectToAction(nameof(Details), new { id = ticket.Id });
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

        var ticket = await _tickets.GetAsync(id);
        if (ticket is null || ticket.CreatedByUserId != user.Id)
        {
            return NotFound();
        }

        return View(ticket);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddMessage(Guid id, string body)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        var ticket = await _tickets.GetAsync(id);
        if (ticket is null || ticket.CreatedByUserId != user.Id)
        {
            return NotFound();
        }

        if (string.IsNullOrWhiteSpace(body) || body.Length > 2000)
        {
            TempData["Error"] = "Введите сообщение (до 2000 символов).";
            return RedirectToAction(nameof(Details), new { id });
        }

        await _tickets.AddMessageAsync(id, user.Id, false, body);
        return RedirectToAction(nameof(Details), new { id });
    }
}
