using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace TaxiPark.Bank.Pages;

[Authorize]
public sealed class IndexModel : PageModel
{
    private readonly BankStore _store;

    public IndexModel(BankStore store)
    {
        _store = store;
    }

    public BankUser? Customer { get; private set; }
    public BankAccount? Account { get; private set; }
    public BankCard? Card { get; private set; }
    public List<BankTransaction> Operations { get; private set; } = new();
    public List<BankAccount> OtherAccounts { get; private set; } = new();
    public string? Error { get; private set; }
    public string? Message { get; private set; }

    [BindProperty]
    public decimal DepositAmount { get; set; }

    [BindProperty]
    public string? DepositDescription { get; set; }

    [BindProperty]
    public decimal WithdrawAmount { get; set; }

    [BindProperty]
    public string? WithdrawDescription { get; set; }

    [BindProperty]
    public decimal TransferAmount { get; set; }

    [BindProperty]
    public Guid TransferTargetAccountId { get; set; }

    [BindProperty]
    public string? TransferDescription { get; set; }

    public IActionResult OnGet()
    {
        if (!Load())
        {
            return RedirectToPage("/Login");
        }

        return Page();
    }

    public IActionResult OnPostDeposit()
    {
        if (!Load())
        {
            return RedirectToPage("/Login");
        }

        try
        {
            _store.Deposit(Account!.Id, DepositAmount, DepositDescription);
            TempData["Message"] = "Баланс увеличен (тестовая операция).";
        }
        catch (BankOperationException exception)
        {
            TempData["Error"] = exception.Message;
        }

        return RedirectToPage();
    }

    public IActionResult OnPostWithdraw()
    {
        if (!Load())
        {
            return RedirectToPage("/Login");
        }

        try
        {
            _store.Withdraw(Account!.Id, WithdrawAmount, WithdrawDescription);
            TempData["Message"] = "Баланс уменьшен (тестовая операция).";
        }
        catch (BankOperationException exception)
        {
            TempData["Error"] = exception.Message;
        }

        return RedirectToPage();
    }

    public IActionResult OnPostTransfer()
    {
        if (!Load())
        {
            return RedirectToPage("/Login");
        }

        try
        {
            _store.Transfer(Account!.Id, TransferTargetAccountId, TransferAmount, TransferDescription);
            TempData["Message"] = "Перевод выполнен.";
        }
        catch (BankOperationException exception)
        {
            TempData["Error"] = exception.Message;
        }

        return RedirectToPage();
    }

    private bool Load()
    {
        var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(idValue, out var userId))
        {
            return false;
        }

        Customer = _store.GetUserById(userId);
        if (Customer is null)
        {
            return false;
        }

        Account = _store.GetAccountForUser(userId);
        if (Account is null)
        {
            return false;
        }

        Card = Account.Cards.FirstOrDefault(card => card.IsActive) ?? Account.Cards.FirstOrDefault();
        Operations = _store.GetOperations(Account.Id, 12);
        OtherAccounts = _store.GetOtherAccounts(Account.Id);
        Message = TempData["Message"] as string;
        Error = TempData["Error"] as string;
        return true;
    }
}
