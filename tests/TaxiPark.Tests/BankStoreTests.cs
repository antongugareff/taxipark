using Microsoft.EntityFrameworkCore;
using TaxiPark.Bank;

namespace TaxiPark.Tests;

public sealed class BankStoreTests : IDisposable
{
    private readonly string _databasePath;
    private readonly BankDbContext _seedContext;
    private readonly BankStore _store;

    public BankStoreTests()
    {
        _databasePath = Path.Combine(Path.GetTempPath(), $"taxipark-bank-{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<BankDbContext>()
            .UseSqlite($"Data Source={_databasePath}")
            .Options;
        var factory = new TestFactory(options);
        _seedContext = factory.CreateDbContext();
        _seedContext.Database.EnsureCreated();
        BankSeeder.Seed(_seedContext, "TestPass123!");
        _store = new BankStore(factory);
    }

    [Fact]
    public void Seed_creates_two_users_with_accounts_and_cards()
    {
        var customer = _store.GetUserByEmail("customer@taxipark.local");
        var driver = _store.GetUserByEmail("driver1@taxipark.local");

        Assert.NotNull(customer?.Account);
        Assert.NotNull(driver?.Account);
        Assert.Equal(10_000m, customer!.Account!.Balance);
        Assert.Equal(0m, driver!.Account!.Balance);
        Assert.Equal(2, _seedContext.BankUsers.Count());
        Assert.Equal(2, _seedContext.Cards.Count());
    }

    [Fact]
    public void Authorization_holds_money_and_capture_debits_account()
    {
        var customer = _store.GetUserByEmail("customer@taxipark.local")!;
        var payment = NewPayment(500m);
        _store.AddPayment(payment);

        var started = _store.Start3ds(payment.Id, "4111 1111 1111 1111");
        var authorized = _store.AuthorizePayment(payment.Id);

        Assert.NotNull(started);
        Assert.NotNull(authorized);
        Assert.Equal("Requires3DS", started!.Status);
        Assert.Equal("Authorized", authorized!.Status);
        Assert.NotNull(authorized.CardToken);
        Assert.Equal(10_000m, _store.GetUserByEmail(customer.Email)!.Account!.Balance);
        Assert.DoesNotContain(_store.GetOperations(customer.Account!.Id), operation => operation.Type == "Payment");

        var captured = _store.CapturePayment(payment.Id, 500m);

        Assert.NotNull(captured);
        Assert.Equal("Captured", captured!.Status);
        Assert.Equal(500m, captured.CapturedAmount);
        Assert.Equal(9_500m, _store.GetUserByEmail(customer.Email)!.Account!.Balance);
        Assert.Contains(_store.GetOperations(customer.Account!.Id), operation => operation.Type == "Payment" && operation.Amount == 500m);
    }

    [Fact]
    public void Charge_and_refund_change_balance()
    {
        var customer = _store.GetUserByEmail("customer@taxipark.local")!;
        var payment = NewPayment(10m);
        _store.AddPayment(payment);
        _store.Start3ds(payment.Id, "4111 1111 1111 1111");
        var paid = _store.AuthorizePayment(payment.Id)!;
        _store.CapturePayment(payment.Id, 10m);
        var token = paid.CardToken!;

        _store.AddCharge(token, 100m, "charge:test");
        Assert.Equal(9_890m, _store.GetUserByEmail(customer.Email)!.Account!.Balance);

        _store.AddRefund(token, 40m, "refund:test");
        Assert.Equal(9_930m, _store.GetUserByEmail(customer.Email)!.Account!.Balance);
    }

    [Fact]
    public void Transfer_moves_money_between_client_and_driver()
    {
        var customer = _store.GetUserByEmail("customer@taxipark.local")!;
        var driver = _store.GetUserByEmail("driver1@taxipark.local")!;

        _store.Transfer(customer.Account!.Id, driver.Account!.Id, 250m, "test transfer");

        Assert.Equal(9_750m, _store.GetUserByEmail(customer.Email)!.Account!.Balance);
        Assert.Equal(250m, _store.GetUserByEmail(driver.Email)!.Account!.Balance);
    }

    [Fact]
    public void Payout_credits_driver_bank_account()
    {
        var driver = _store.GetUserByEmail("driver1@taxipark.local")!;

        var payout = _store.AddPayout(Guid.NewGuid(), driver.Email, 300m, "Card", "4222 2222 2222 2222", "payout:test");

        Assert.Equal("Paid", payout.Status);
        Assert.Equal(300m, _store.GetUserByEmail(driver.Email)!.Account!.Balance);
        Assert.Contains(_store.GetOperations(driver.Account!.Id), operation => operation.Type == "Payout" && operation.Amount == 300m);
    }

    [Fact]
    public void Partial_capture_and_void_finalize_the_hold()
    {
        var customer = _store.GetUserByEmail("customer@taxipark.local")!;
        var payment = NewPayment(500m);
        _store.AddPayment(payment);
        _store.Start3ds(payment.Id, "4111 1111 1111 1111");
        _store.AuthorizePayment(payment.Id);

        var partial = _store.CapturePayment(payment.Id, 150m);
        Assert.Equal("PartiallyCaptured", partial!.Status);
        Assert.Equal(150m, partial.CapturedAmount);

        var voided = _store.VoidPayment(payment.Id);
        Assert.Equal("Captured", voided!.Status);
        Assert.Equal(150m, voided.CapturedAmount);
        Assert.Equal(9_850m, _store.GetUserByEmail(customer.Email)!.Account!.Balance);
    }

    [Fact]
    public void Void_authorized_payment_does_not_debit_account()
    {
        var customer = _store.GetUserByEmail("customer@taxipark.local")!;
        var payment = NewPayment(500m);
        _store.AddPayment(payment);
        _store.Start3ds(payment.Id, "4111 1111 1111 1111");
        _store.AuthorizePayment(payment.Id);

        var voided = _store.VoidPayment(payment.Id);

        Assert.Equal("Voided", voided!.Status);
        Assert.Equal(10_000m, _store.GetUserByEmail(customer.Email)!.Account!.Balance);
        Assert.DoesNotContain(_store.GetOperations(customer.Account!.Id), operation => operation.Type == "Payment");
    }

    [Fact]
    public void Withdrawal_above_balance_is_rejected()
    {
        var customer = _store.GetUserByEmail("customer@taxipark.local")!;
        Assert.Throws<BankOperationException>(() => _store.Withdraw(customer.Account!.Id, 100_000m, "too much"));
    }

    private static BankPayment NewPayment(decimal amount)
        => new()
        {
            Id = Guid.NewGuid().ToString("N"),
            OrderId = Guid.NewGuid(),
            Amount = amount,
            Status = "Pending",
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

    public void Dispose()
    {
        _seedContext.Dispose();
        if (File.Exists(_databasePath))
        {
            File.Delete(_databasePath);
        }

        foreach (var suffix in new[] { "-shm", "-wal" })
        {
            var path = _databasePath + suffix;
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    private sealed class TestFactory : IDbContextFactory<BankDbContext>
    {
        private readonly DbContextOptions<BankDbContext> _options;

        public TestFactory(DbContextOptions<BankDbContext> options)
        {
            _options = options;
        }

        public BankDbContext CreateDbContext() => new(_options);
    }
}
