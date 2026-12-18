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
                    "\"status\" IN ('New', 'Assigned', 'DriverEnRoute', 'Arrived', 'InProgress', 'Completed', 'Cancelled')");
                table.HasCheckConstraint("ck_orders_customer",
                    "\"customer_user_id\" IS NOT NULL OR (\"customer_name\" IS NOT NULL AND \"customer_phone\" IS NOT NULL)");
                table.HasCheckConstraint("ck_orders_pickup_latitude",
                    "\"pickup_latitude\" BETWEEN -90 AND 90");
                table.HasCheckConstraint("ck_orders_pickup_longitude",
                    "\"pickup_longitude\" BETWEEN -180 AND 180");
                table.HasCheckConstraint("ck_orders_dropoff_latitude",
                    "\"dropoff_latitude\" BETWEEN -90 AND 90");
                table.HasCheckConstraint("ck_orders_dropoff_longitude",
                    "\"dropoff_longitude\" BETWEEN -180 AND 180");
            });

            entity.HasKey(order => order.Id);
            entity.Property(order => order.CustomerName).HasMaxLength(200);
            entity.Property(order => order.CustomerPhone).HasMaxLength(30);
            entity.Property(order => order.PickupAddress).HasMaxLength(500);
            entity.Property(order => order.DropoffAddress).HasMaxLength(500);
            entity.Property(order => order.CancellationReason).HasMaxLength(500);
            entity.Property(order => order.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(order => order.TariffBaseFee).HasPrecision(12, 2).IsRequired();
            entity.Property(order => order.TariffPerKmRate).HasPrecision(12, 2).IsRequired();
            entity.Property(order => order.EstimatedPrice).HasPrecision(12, 2).IsRequired();
            entity.Property(order => order.FinalPrice).HasPrecision(12, 2);
            entity.Property(order => order.CreatedAtUtc).IsRequired();

            entity.HasIndex(order => order.Status);
            entity.HasIndex(order => order.CustomerUserId);
            entity.HasIndex(order => order.AssignedDriverId);
            entity.HasIndex(order => order.AssignedDriverId)
                .IsUnique()
                .HasFilter("assigned_driver_id IS NOT NULL AND status IN ('Assigned', 'DriverEnRoute', 'Arrived', 'InProgress')")
                .HasDatabaseName("ux_orders_active_driver");

            entity.HasOne(order => order.Tariff)
                .WithMany(tariff => tariff.Orders)
                .HasForeignKey(order => order.TariffId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(order => order.AssignedDriver)
                .WithMany(driver => driver.AssignedOrders)
                .HasForeignKey(order => order.AssignedDriverId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(order => order.CustomerUserId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(order => order.CreatedByUserId)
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
    }
}
