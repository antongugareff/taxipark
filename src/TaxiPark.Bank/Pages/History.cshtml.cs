using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace TaxiPark.Bank.Pages;

[Authorize]
public sealed class HistoryModel : PageModel
{
    private readonly BankStore _store;

    public HistoryModel(BankStore store)
    {
        _store = store;
    }

    public BankUser? Customer { get; private set; }
    public BankAccount? Account { get; private set; }
    public List<BankTransaction> Operations { get; private set; } = new();

    public IActionResult OnGet()
    {
        var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(idValue, out var userId))
        {
            return RedirectToPage("/Login");
        }

        Customer = _store.GetUserById(userId);
        Account = _store.GetAccountForUser(userId);
        if (Customer is null || Account is null)
        {
            return RedirectToPage("/Login");
        }

        Operations = _store.GetOperations(Account.Id);
        return Page();
    }
}
