using EFCore.NamingConventions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Identity;
using TaxiPark.Infrastructure.Persistence;
using TaxiPark.Web.Services;

namespace TaxiPark.Tests;

public sealed class PaymentAuthorizationTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly FakeBankGateway _bank;
    private readonly PaymentService _payments;
    private readonly ApplicationUser _customer;
    private readonly Tariff _tariff;

    public PaymentAuthorizationTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .UseSnakeCaseNamingConvention()
            .Options;
        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();
        _bank = new FakeBankGateway();
        _payments = new PaymentService(_db, _bank, new LedgerService(_db));
        _customer = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = "customer@test.local",
            NormalizedUserName = "CUSTOMER@TEST.LOCAL",
            Email = "customer@test.local",
            NormalizedEmail = "CUSTOMER@TEST.LOCAL",
            EmailConfirmed = true,
            FullName = "Тестовый Клиент",
            PhoneNumber = "+7 900 000-00-00"
        };
        _tariff = new Tariff { Name = "Тест", BaseFee = 100m, PerKmRate = 20m };
        _db.Users.Add(_customer);
        _db.Tariffs.Add(_tariff);
        _db.SaveChanges();
    }

    [Fact]
    public async Task Authorization_starts_search_without_capturing_money()
    {
        var order = NewOrder();
        _db.Orders.Add(order);
        await _db.SaveChangesAsync();

        var checkout = await _payments.CreateCheckoutAsync(order, PaymentPurpose.Order, 100m, "http://return", null);
        var pending = await _db.Payments.SingleAsync(item => item.Id == checkout.PaymentId);
        _bank.Authorize(pending.ProviderPaymentId!);
        var payment = await _payments.CompletePaymentAsync(checkout.PaymentId);

        Assert.NotNull(payment);
        Assert.Equal(PaymentStatus.Authorized, payment!.Status);
        Assert.Equal(100m, payment.AuthorizedAmount);
        Assert.Equal(0m, payment.CapturedAmount);
        Assert.Equal(OrderStatus.Searching, order.Status);
        Assert.Equal(0, _db.LedgerEntries.Count());
    }

    [Fact]
    public async Task Capture_debits_money_and_creates_sale_receipt()
    {
        var (order, payment) = await AuthorizedOrderAsync();

        var captured = await _payments.CaptureOrderPaymentsAsync(order.Id);

        Assert.Equal(100m, captured);
        Assert.Equal(PaymentStatus.Captured, payment.Status);
        Assert.Equal(100m, payment.CapturedAmount);
        Assert.Equal(100m, _bank.Captured[(string)payment.ProviderPaymentId!]);
        Assert.Single(_db.Receipts.Where(receipt => receipt.OrderId == order.Id));
    }

    [Fact]
    public async Task Partial_capture_releases_the_rest_and_keeps_a_partial_receipt()
    {
        var (order, payment) = await AuthorizedOrderAsync();

        await _payments.CaptureOrderPaymentsAsync(order.Id, 40m, "Платная отмена");

        Assert.Equal(PaymentStatus.PartiallyCaptured, payment.Status);
        Assert.Equal(40m, payment.CapturedAmount);
        Assert.Equal(40m, _bank.Captured[(string)payment.ProviderPaymentId!]);
        Assert.Contains(_bank.Voided, id => id == payment.ProviderPaymentId);
        Assert.Equal(40m, _db.LedgerEntries.Where(entry => entry.OrderId == order.Id).Sum(entry => entry.Debit));
        Assert.Equal(40m, _db.Receipts.Single(receipt => receipt.OrderId == order.Id).Amount);
    }

    [Fact]
    public async Task Void_before_capture_leaves_no_money_and_no_receipt()
    {
        var (order, payment) = await AuthorizedOrderAsync();

        await _payments.VoidOrderPaymentsAsync(order.Id, "Отмена");

        Assert.Equal(PaymentStatus.Voided, payment.Status);
        Assert.Equal(0m, payment.CapturedAmount);
        Assert.Contains(_bank.Voided, id => id == payment.ProviderPaymentId);
        Assert.Equal(0, _db.LedgerEntries.Count());
        Assert.Empty(_db.Receipts.Where(receipt => receipt.OrderId == order.Id));
    }

    private async Task<(Order Order, Payment Payment)> AuthorizedOrderAsync()
    {
        var order = NewOrder();
        _db.Orders.Add(order);
        await _db.SaveChangesAsync();

        var checkout = await _payments.CreateCheckoutAsync(order, PaymentPurpose.Order, 100m, "http://return", null);
        var pending = await _db.Payments.SingleAsync(item => item.Id == checkout.PaymentId);
        _bank.Authorize(pending.ProviderPaymentId!);
        var payment = await _payments.CompletePaymentAsync(checkout.PaymentId);

        return (order, payment!);
    }

    private Order NewOrder() => new()
    {
        CustomerUserId = _customer.Id,
        CustomerName = _customer.FullName,
        CustomerPhone = _customer.PhoneNumber!,
        PickupLatitude = 52.0456,
        PickupLongitude = 47.3794,
        PickupAddress = "Вольск, тестовая 1",
        DropoffLatitude = 52.0500,
        DropoffLongitude = 47.3900,
        DropoffAddress = "Вольск, тестовая 2",
        TariffId = _tariff.Id,
        TariffBaseFee = _tariff.BaseFee,
        TariffPerKmRate = _tariff.PerKmRate,
        Status = OrderStatus.AwaitingPayment,
        BasePrice = 100m,
        TotalPrice = 100m,
        WaitFreeMinutes = 2,
        WaitPaidMinutes = 15,
        WaitInitialPercent = 5m,
        WaitStepPercent = 1m,
        WaitMaxPercent = 20m,
        AutoCancelMinutes = 15,
        BoostStep = 50,
        BoostMaxPercent = 100m,
        CancelDistanceThresholdPercent = 20m,
        CancelFeePercent = 20m,
        DriverSharePercent = 90m,
        AcquiringFeePercent = 2.5m,
        CreatedAtUtc = DateTimeOffset.UtcNow
    };

    private sealed class FakeBankGateway : IBankGateway
    {
        private readonly Dictionary<string, BankPaymentInfo> _payments = new();
        public Dictionary<string, decimal> Captured { get; } = new();
        public HashSet<string> Voided { get; } = new();

        public Task<BankPaymentInfo> CreatePaymentAsync(
            Guid orderId, decimal amount, string returnUrl, string? webhookUrl, CancellationToken cancellationToken = default)
        {
            var id = Guid.NewGuid().ToString("N");
            var payment = new BankPaymentInfo(id, orderId, amount, "Pending", "http://bank/pay/" + id, null, null, 0m);
            _payments[id] = payment;
            return Task.FromResult(payment);
        }

        public Task<BankPaymentInfo> GetPaymentAsync(string paymentId, CancellationToken cancellationToken = default)
            => Task.FromResult(_payments[paymentId]);

        public Task<BankPaymentInfo> CapturePaymentAsync(
            string paymentId, decimal amount, CancellationToken cancellationToken = default)
        {
            var payment = _payments[paymentId];
            Captured[paymentId] = Captured.GetValueOrDefault(paymentId) + amount;
            var updated = payment with { Status = Captured[paymentId] >= payment.Amount ? "Captured" : "PartiallyCaptured", CapturedAmount = Captured[paymentId] };
            _payments[paymentId] = updated;
            return Task.FromResult(updated);
        }

        public Task<BankPaymentInfo> VoidPaymentAsync(string paymentId, CancellationToken cancellationToken = default)
        {
            Voided.Add(paymentId);
            var payment = _payments[paymentId] with { Status = "Voided" };
            _payments[paymentId] = payment;
            return Task.FromResult(payment);
        }

        public void Authorize(string paymentId)
        {
            var payment = _payments[paymentId];
            _payments[paymentId] = payment with { Status = "Authorized", CardToken = "token", CardMask = "**** 1111" };
        }

        public Task<BankChargeInfo> ChargeCardAsync(string cardToken, decimal amount, string reference, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<BankRefundInfo> RefundCardAsync(string cardToken, decimal amount, string reference, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<BankPayoutInfo> PayoutAsync(Guid driverId, string? driverEmail, decimal amount, string method, string destination, string reference, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
