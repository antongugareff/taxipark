using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace TaxiPark.Bank.Pages;

[Authorize]
public sealed class CardModel : PageModel
{
    private readonly BankStore _store;

    public CardModel(BankStore store)
    {
        _store = store;
    }

    public BankUser? Customer { get; private set; }
    public BankAccount? Account { get; private set; }
    public BankCard? Card { get; private set; }

    public IActionResult OnGet()
    {
        var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(idValue, out var userId))
        {
            return RedirectToPage("/Login");
        }

        Customer = _store.GetUserById(userId);
        Account = _store.GetAccountForUser(userId);
        Card = Account?.Cards.FirstOrDefault(card => card.IsActive) ?? Account?.Cards.FirstOrDefault();
        return Customer is null || Account is null ? RedirectToPage("/Login") : Page();
    }
}
