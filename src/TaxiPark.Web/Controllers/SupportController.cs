using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TaxiPark.Core.Security;
using TaxiPark.Infrastructure.Identity;
using TaxiPark.Web.Services;

namespace TaxiPark.Web.Controllers;

[Authorize(Roles = $"{RoleNames.Support},{RoleNames.Admin}")]
public sealed class SupportController : Controller
{
    private readonly TicketService _tickets;
    private readonly UserManager<ApplicationUser> _users;

    public SupportController(TicketService tickets, UserManager<ApplicationUser> users)
    {
        _tickets = tickets;
        _users = users;
    }

    public async Task<IActionResult> Index()
    {
        return View(await _tickets.GetAllAsync());
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var ticket = await _tickets.GetAsync(id);
        if (ticket is null)
        {
            return NotFound();
        }

        return View(ticket);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Resolve(Guid id, bool refund, string? note)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        try
        {
            await _tickets.ResolveAsync(id, user.Id, refund, note);
            TempData["Success"] = refund ? "Средства возвращены." : "Тикет закрыт, удержание оставлено.";
        }
        catch (InvalidOperationException exception)
        {
            TempData["Error"] = exception.Message;
        }

        return RedirectToAction(nameof(Details), new { id });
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

        await _tickets.AddMessageAsync(id, user.Id, true, body);
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> IssueDriverNoShowFine(Guid id)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        try
        {
            await _tickets.IssueDriverNoShowFineAsync(id, user.Id);
            TempData["Success"] = "Штраф водителю за неявку применён.";
        }
        catch (InvalidOperationException exception)
        {
            TempData["Error"] = exception.Message;
        }

        return RedirectToAction(nameof(Details), new { id });
    }
}
