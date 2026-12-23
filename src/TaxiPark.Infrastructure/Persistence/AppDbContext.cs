using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Identity;

namespace TaxiPark.Infrastructure.Persistence;

public sealed class AppDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<Car> Cars => Set<Car>();
    public DbSet<Driver> Drivers => Set<Driver>();
    public DbSet<Tariff> Tariffs => Set<Tariff>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<DriverPosition> DriverPositions => Set<DriverPosition>();
    public DbSet<OrderStatusHistory> OrderStatusHistory => Set<OrderStatusHistory>();
    public DbSet<DriverOffer> DriverOffers => Set<DriverOffer>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<ProviderEvent> ProviderEvents => Set<ProviderEvent>();
    public DbSet<Receipt> Receipts => Set<Receipt>();
    public DbSet<Refund> Refunds => Set<Refund>();
    public DbSet<Charge> Charges => Set<Charge>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<TicketMessage> TicketMessages => Set<TicketMessage>();
    public DbSet<PayoutRequest> PayoutRequests => Set<PayoutRequest>();
    public DbSet<LedgerAccount> LedgerAccounts => Set<LedgerAccount>();
    public DbSet<LedgerTransaction> LedgerTransactions => Set<LedgerTransaction>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<SettingChange> SettingChanges => Set<SettingChange>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ApplicationUser>().ToTable("asp_net_users");
        modelBuilder.Entity<IdentityRole<Guid>>().ToTable("asp_net_roles");
        modelBuilder.Entity<IdentityUserRole<Guid>>().ToTable("asp_net_user_roles");
        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("asp_net_user_claims");
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("asp_net_user_logins");
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("asp_net_user_tokens");
        modelBuilder.Entity<IdentityRoleClaim<Guid>>().ToTable("asp_net_role_claims");

        modelBuilder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(user => user.FullName).HasMaxLength(200).IsRequired();
            entity.Property(user => user.CreatedAtUtc).IsRequired();
            entity.Property(user => user.BankCardToken).HasMaxLength(200);
            entity.Property(user => user.BankCardMask).HasMaxLength(40);
        });

        modelBuilder.Entity<Car>(entity =>
        {
            entity.ToTable("cars", table =>
                table.HasCheckConstraint("ck_cars_year", "year IS NULL OR (year >= 1950 AND year <= 2100)"));
            entity.HasKey(car => car.Id);
            entity.Property(car => car.PlateNumber).HasMaxLength(20).IsRequired();
            entity.Property(car => car.Model).HasMaxLength(100).IsRequired();
            entity.Property(car => car.Color).HasMaxLength(50);
            entity.Property(car => car.IsActive).IsRequired();
            entity.Property(car => car.CreatedAtUtc).IsRequired();
            entity.HasIndex(car => car.PlateNumber).IsUnique();
            entity.HasIndex(car => car.DriverId);
            entity.HasOne(car => car.Driver)
                .WithMany(driver => driver.Cars)
                .HasForeignKey(car => car.DriverId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Driver>(entity =>
        {
            entity.ToTable("drivers");
            entity.HasKey(driver => driver.Id);
            entity.Property(driver => driver.LicenseNumber).HasMaxLength(50);
            entity.Property(driver => driver.IsOnline).IsRequired();
            entity.Property(driver => driver.IsActive).IsRequired();
            entity.Property(driver => driver.CreatedAtUtc).IsRequired();

            entity.HasIndex(driver => driver.UserId).IsUnique();
            entity.HasIndex(driver => driver.CarId)
                .IsUnique()
                .HasFilter("car_id IS NOT NULL")
                .HasDatabaseName("ux_drivers_car_id");

            entity.HasOne(driver => driver.Car)
                .WithMany()
                .HasForeignKey(driver => driver.CarId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(driver => driver.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Tariff>(entity =>
        {
            entity.ToTable("tariffs", table =>
                table.HasCheckConstraint("ck_tariffs_amounts", "base_fee >= 0 AND per_km_rate >= 0"));
            entity.HasKey(tariff => tariff.Id);
            entity.Property(tariff => tariff.Name).HasMaxLength(100).IsRequired();
            entity.Property(tariff => tariff.BaseFee).HasPrecision(12, 2).IsRequired();
            entity.Property(tariff => tariff.PerKmRate).HasPrecision(12, 2).IsRequired();
            entity.Property(tariff => tariff.IsActive).IsRequired();
            entity.Property(tariff => tariff.CreatedAtUtc).IsRequired();
            entity.HasIndex(tariff => tariff.Name).IsUnique();
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.ToTable("orders", table =>
            {
                table.HasCheckConstraint("ck_orders_status",
                    "\"status\" IN ('AwaitingPayment', 'Searching', 'Accepted', 'DriverEnRoute', 'Arrived', 'InProgress', 'Completed', 'Cancelled')");
                table.HasCheckConstraint("ck_orders_pickup_latitude",
                    "\"pickup_latitude\" BETWEEN -90 AND 90");
                table.HasCheckConstraint("ck_orders_pickup_longitude",
                    "\"pickup_longitude\" BETWEEN -180 AND 180");
                table.HasCheckConstraint("ck_orders_dropoff_latitude",
                    "\"dropoff_latitude\" BETWEEN -90 AND 90");
                table.HasCheckConstraint("ck_orders_dropoff_longitude",
                    "\"dropoff_longitude\" BETWEEN -180 AND 180");
                table.HasCheckConstraint("ck_orders_rating", "customer_rating IS NULL OR (customer_rating >= 1 AND customer_rating <= 5)");
                table.HasCheckConstraint("ck_orders_prices",
                    "\"base_price\" >= 0 AND \"boost_amount\" >= 0 AND \"total_price\" >= 0");
            });

            entity.HasKey(order => order.Id);
            entity.Property(order => order.CustomerName).HasMaxLength(200).IsRequired();
            entity.Property(order => order.CustomerPhone).HasMaxLength(30).IsRequired();
            entity.Property(order => order.PickupAddress).HasMaxLength(500).IsRequired();
            entity.Property(order => order.DropoffAddress).HasMaxLength(500).IsRequired();
            entity.Property(order => order.Comment).HasMaxLength(200);
            entity.Property(order => order.CancellationReason).HasMaxLength(500);
            entity.Property(order => order.RouteSource).HasMaxLength(30);
            entity.Property(order => order.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(order => order.TariffBaseFee).HasPrecision(12, 2).IsRequired();
            entity.Property(order => order.TariffPerKmRate).HasPrecision(12, 2).IsRequired();
            entity.Property(order => order.BasePrice).HasPrecision(12, 2).IsRequired();
            entity.Property(order => order.BoostAmount).HasPrecision(12, 2).IsRequired();
            entity.Property(order => order.TotalPrice).HasPrecision(12, 2).IsRequired();
            entity.Property(order => order.FinalPrice).HasPrecision(12, 2);
            entity.Property(order => order.WaitInitialPercent).HasPrecision(5, 2).IsRequired();
            entity.Property(order => order.WaitStepPercent).HasPrecision(5, 2).IsRequired();
            entity.Property(order => order.WaitMaxPercent).HasPrecision(5, 2).IsRequired();
            entity.Property(order => order.WaitFeeAmount).HasPrecision(12, 2);
            entity.Property(order => order.BoostMaxPercent).HasPrecision(5, 2).IsRequired();
            entity.Property(order => order.CancelDistanceThresholdPercent).HasPrecision(5, 2).IsRequired();
            entity.Property(order => order.CancelFeePercent).HasPrecision(5, 2).IsRequired();
            entity.Property(order => order.DriverSharePercent).HasPrecision(5, 2).IsRequired();
            entity.Property(order => order.AcquiringFeePercent).HasPrecision(5, 2).IsRequired();
            entity.Property(order => order.CreatedAtUtc).IsRequired();

            entity.HasIndex(order => order.Status);
            entity.HasIndex(order => order.CustomerUserId);
            entity.HasIndex(order => order.AssignedDriverId);
            entity.HasIndex(order => order.AssignedCarId);
            entity.HasIndex(order => order.CustomerUserId)
                .IsUnique()
                .HasFilter("customer_user_id IS NOT NULL AND status IN ('AwaitingPayment', 'Searching', 'Accepted', 'DriverEnRoute', 'Arrived', 'InProgress')")
                .HasDatabaseName("ux_orders_active_customer");
            entity.HasIndex(order => order.AssignedDriverId)
                .IsUnique()
                .HasFilter("assigned_driver_id IS NOT NULL AND status IN ('Accepted', 'DriverEnRoute', 'Arrived', 'InProgress')")
                .HasDatabaseName("ux_orders_active_driver");

            entity.HasOne(order => order.Tariff)
                .WithMany(tariff => tariff.Orders)
                .HasForeignKey(order => order.TariffId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(order => order.AssignedDriver)
                .WithMany(driver => driver.AssignedOrders)
                .HasForeignKey(order => order.AssignedDriverId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(order => order.AssignedCar)
                .WithMany()
                .HasForeignKey(order => order.AssignedCarId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(order => order.CustomerUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Trip>(entity =>
        {
            entity.ToTable("trips");
            entity.HasKey(trip => trip.Id);
            entity.Property(trip => trip.StartedAtUtc).IsRequired();

            entity.HasIndex(trip => trip.OrderId).IsUnique();
            entity.HasIndex(trip => trip.DriverId);

            entity.HasOne(trip => trip.Order)
                .WithOne(order => order.Trip)
                .HasForeignKey<Trip>(trip => trip.OrderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(trip => trip.Driver)
                .WithMany(driver => driver.Trips)
                .HasForeignKey(trip => trip.DriverId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(trip => trip.Car)
                .WithMany(car => car.Trips)
                .HasForeignKey(trip => trip.CarId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DriverPosition>(entity =>
        {
            entity.ToTable("driver_positions");
            entity.HasKey(position => position.Id);
            entity.Property(position => position.Id).ValueGeneratedOnAdd();
            entity.Property(position => position.Source).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(position => position.RecordedAtUtc).IsRequired();
            entity.Property(position => position.ReceivedAtUtc).IsRequired();

            entity.HasIndex(position => new { position.DriverId, position.RecordedAtUtc });
            entity.HasIndex(position => new { position.TripId, position.RecordedAtUtc })
                .HasFilter("trip_id IS NOT NULL");

            entity.HasOne(position => position.Driver)
                .WithMany(driver => driver.Positions)
                .HasForeignKey(position => position.DriverId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(position => position.Trip)
                .WithMany(trip => trip.Positions)
                .HasForeignKey(position => position.TripId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<OrderStatusHistory>(entity =>
        {
            entity.ToTable("order_status_history");
            entity.HasKey(history => history.Id);
            entity.Property(history => history.Id).ValueGeneratedOnAdd();
            entity.Property(history => history.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(history => history.ChangedAtUtc).IsRequired();
            entity.Property(history => history.Comment).HasMaxLength(500);

            entity.HasIndex(history => new { history.OrderId, history.ChangedAtUtc });

            entity.HasOne(history => history.Order)
                .WithMany(order => order.StatusHistory)
                .HasForeignKey(history => history.OrderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(history => history.ChangedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<DriverOffer>(entity =>
        {
            entity.ToTable("driver_offers");
            entity.HasKey(offer => offer.Id);
            entity.Property(offer => offer.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(offer => offer.OfferedPrice).HasPrecision(12, 2).IsRequired();
            entity.HasIndex(offer => new { offer.OrderId, offer.OfferRound });
            entity.HasIndex(offer => offer.DriverId);
            entity.HasIndex(offer => offer.DriverId)
                .IsUnique()
                .HasFilter("status = 'Pending'")
                .HasDatabaseName("ux_driver_offers_pending_driver");
            entity.HasIndex(offer => offer.OrderId)
                .IsUnique()
                .HasFilter("status = 'Pending'")
                .HasDatabaseName("ux_driver_offers_pending_order");

            entity.HasOne(offer => offer.Order)
                .WithMany(order => order.Offers)
                .HasForeignKey(offer => offer.OrderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(offer => offer.Driver)
                .WithMany()
                .HasForeignKey(offer => offer.DriverId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Payment>(entity =>
        {
            entity.ToTable("payments");
            entity.HasKey(payment => payment.Id);
            entity.Property(payment => payment.Purpose).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(payment => payment.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(payment => payment.Amount).HasPrecision(12, 2).IsRequired();
            entity.Property(payment => payment.AuthorizedAmount).HasPrecision(12, 2).IsRequired();
            entity.Property(payment => payment.CapturedAmount).HasPrecision(12, 2).IsRequired();
            entity.Property(payment => payment.RefundedAmount).HasPrecision(12, 2).IsRequired();
            entity.Property(payment => payment.Provider).HasMaxLength(100).IsRequired();
            entity.Property(payment => payment.ProviderPaymentId).HasMaxLength(200);
            entity.Property(payment => payment.CardToken).HasMaxLength(200);
            entity.Property(payment => payment.CardMask).HasMaxLength(40);
            entity.Property(payment => payment.PayUrl).HasMaxLength(1000);
            entity.Property(payment => payment.FailureReason).HasMaxLength(500);

            entity.HasIndex(payment => payment.OrderId);
            entity.HasIndex(payment => payment.Status);
            entity.HasIndex(payment => payment.ProviderPaymentId);

            entity.HasOne(payment => payment.Order)
                .WithMany(order => order.Payments)
                .HasForeignKey(payment => payment.OrderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(payment => payment.CustomerUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ProviderEvent>(entity =>
        {
            entity.ToTable("provider_events");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Id).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Provider).HasMaxLength(100).IsRequired();
            entity.Property(item => item.EventType).HasMaxLength(100).IsRequired();
            entity.Property(item => item.PaymentProviderId).HasMaxLength(200);
            entity.Property(item => item.Error).HasMaxLength(1000);
            entity.HasIndex(item => item.PaymentProviderId);
            entity.HasIndex(item => item.ReceivedAtUtc);
        });

        modelBuilder.Entity<Receipt>(entity =>
        {
            entity.ToTable("receipts");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(item => item.Number).HasMaxLength(80).IsRequired();
            entity.Property(item => item.Amount).HasPrecision(12, 2).IsRequired();
            entity.Property(item => item.Description).HasMaxLength(500).IsRequired();
            entity.Property(item => item.FiscalId).HasMaxLength(200);
            entity.HasIndex(item => item.OrderId);
            entity.HasIndex(item => item.PaymentId);
            entity.HasIndex(item => item.RefundId);
            entity.HasOne(item => item.Order)
                .WithMany(order => order.Receipts)
                .HasForeignKey(item => item.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Refund>(entity =>
        {
            entity.ToTable("refunds");
            entity.HasKey(refund => refund.Id);
            entity.Property(refund => refund.Amount).HasPrecision(12, 2).IsRequired();
            entity.Property(refund => refund.Reason).HasMaxLength(500);
            entity.Property(refund => refund.BankRefundId).HasMaxLength(200);
            entity.HasIndex(refund => refund.OrderId);
            entity.HasOne(refund => refund.Order)
                .WithMany(order => order.Refunds)
                .HasForeignKey(refund => refund.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(refund => refund.CustomerUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Charge>(entity =>
        {
            entity.ToTable("charges");
            entity.HasKey(charge => charge.Id);
            entity.Property(charge => charge.Type).HasConversion<string>().HasMaxLength(40).IsRequired();
            entity.Property(charge => charge.Payer).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(charge => charge.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(charge => charge.Amount).HasPrecision(12, 2).IsRequired();
            entity.Property(charge => charge.DriverSharePercent).HasPrecision(5, 2).IsRequired();
            entity.Property(charge => charge.Description).HasMaxLength(500);
            entity.HasIndex(charge => charge.OrderId);
            entity.HasIndex(charge => charge.Status);
            entity.HasIndex(charge => charge.FreezeUntilUtc);
            entity.HasOne(charge => charge.Order)
                .WithMany(order => order.Charges)
                .HasForeignKey(charge => charge.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(charge => charge.Driver)
                .WithMany()
                .HasForeignKey(charge => charge.DriverId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(charge => charge.PayerUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Ticket>(entity =>
        {
            entity.ToTable("tickets");
            entity.HasKey(ticket => ticket.Id);
            entity.Property(ticket => ticket.Type).HasConversion<string>().HasMaxLength(30).IsRequired();
            entity.Property(ticket => ticket.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(ticket => ticket.Subject).HasMaxLength(200).IsRequired();
            entity.Property(ticket => ticket.Description).HasMaxLength(2000).IsRequired();
            entity.Property(ticket => ticket.Resolution).HasMaxLength(50);
            entity.Property(ticket => ticket.ResolutionNote).HasMaxLength(2000);
            entity.HasIndex(ticket => ticket.Status);
            entity.HasIndex(ticket => ticket.CreatedByUserId);
            entity.HasIndex(ticket => ticket.ChargeId)
                .IsUnique()
                .HasFilter("charge_id IS NOT NULL")
                .HasDatabaseName("ux_tickets_charge");
            entity.HasOne(ticket => ticket.Order)
                .WithMany(order => order.Tickets)
                .HasForeignKey(ticket => ticket.OrderId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(ticket => ticket.Charge)
                .WithOne(charge => charge.Ticket)
                .HasForeignKey<Ticket>(ticket => ticket.ChargeId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(ticket => ticket.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(ticket => ticket.ResolvedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<TicketMessage>(entity =>
        {
            entity.ToTable("ticket_messages");
            entity.HasKey(message => message.Id);
            entity.Property(message => message.Id).ValueGeneratedOnAdd();
            entity.Property(message => message.Body).HasMaxLength(2000).IsRequired();
            entity.HasIndex(message => new { message.TicketId, message.CreatedAtUtc });
            entity.HasOne(message => message.Ticket)
                .WithMany(ticket => ticket.Messages)
                .HasForeignKey(message => message.TicketId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(message => message.AuthorUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PayoutRequest>(entity =>
        {
            entity.ToTable("payout_requests");
            entity.HasKey(payout => payout.Id);
            entity.Property(payout => payout.Method).HasConversion<string>().HasMaxLength(10).IsRequired();
            entity.Property(payout => payout.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(payout => payout.Amount).HasPrecision(12, 2).IsRequired();
            entity.Property(payout => payout.Destination).HasMaxLength(200).IsRequired();
            entity.Property(payout => payout.ProviderPayoutId).HasMaxLength(200);
            entity.Property(payout => payout.FailureReason).HasMaxLength(500);
            entity.HasIndex(payout => payout.DriverId);
            entity.HasIndex(payout => payout.Status);
            entity.HasOne(payout => payout.Driver)
                .WithMany()
                .HasForeignKey(payout => payout.DriverId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<LedgerAccount>(entity =>
        {
            entity.ToTable("ledger_accounts");
            entity.HasKey(account => account.Id);
            entity.Property(account => account.Code).HasMaxLength(100).IsRequired();
            entity.Property(account => account.Name).HasMaxLength(200).IsRequired();
            entity.HasIndex(account => account.Code).IsUnique();
            entity.HasOne(account => account.Driver)
                .WithMany()
                .HasForeignKey(account => account.DriverId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<LedgerTransaction>(entity =>
        {
            entity.ToTable("ledger_transactions");
            entity.HasKey(transaction => transaction.Id);
            entity.Property(transaction => transaction.ReferenceType).HasMaxLength(50).IsRequired();
            entity.Property(transaction => transaction.Description).HasMaxLength(500).IsRequired();
            entity.Property(transaction => transaction.IdempotencyKey).HasMaxLength(200);
            entity.HasIndex(transaction => transaction.IdempotencyKey)
                .IsUnique()
                .HasFilter("idempotency_key IS NOT NULL");
        });

        modelBuilder.Entity<LedgerEntry>(entity =>
        {
            entity.ToTable("ledger_entries");
            entity.HasKey(entry => entry.Id);
            entity.Property(entry => entry.Id).ValueGeneratedOnAdd();
            entity.Property(entry => entry.Debit).HasPrecision(12, 2).IsRequired();
            entity.Property(entry => entry.Credit).HasPrecision(12, 2).IsRequired();
            entity.HasIndex(entry => entry.AccountId);
            entity.HasIndex(entry => entry.TransactionId);
            entity.HasIndex(entry => entry.OrderId);
            entity.HasOne(entry => entry.Transaction)
                .WithMany(transaction => transaction.Entries)
                .HasForeignKey(entry => entry.TransactionId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(entry => entry.Account)
                .WithMany(account => account.Entries)
                .HasForeignKey(entry => entry.AccountId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SystemSetting>(entity =>
        {
            entity.ToTable("system_settings");
            entity.HasKey(setting => setting.Key);
            entity.Property(setting => setting.Key).HasMaxLength(100).IsRequired();
            entity.Property(setting => setting.Value).IsRequired();
            entity.Property(setting => setting.Description).HasMaxLength(500);
        });

        modelBuilder.Entity<SettingChange>(entity =>
        {
            entity.ToTable("setting_changes");
            entity.HasKey(change => change.Id);
            entity.Property(change => change.Key).HasMaxLength(100).IsRequired();
            entity.Property(change => change.NewValue).IsRequired();
            entity.Property(change => change.ChangedByName).HasMaxLength(200);
            entity.HasIndex(change => change.ChangedAtUtc);
        });
    }
}
