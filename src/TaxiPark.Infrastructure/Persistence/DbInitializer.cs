using System.Reflection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaxiPark.Core.Domain;
using TaxiPark.Core.Security;
using TaxiPark.Infrastructure.Identity;

namespace TaxiPark.Infrastructure.Persistence;

/// <summary>
/// Idempotent demo-data seeder: roles, demo accounts, cars, tariffs, drivers,
/// system settings, ledger accounts and the Volsk service boundary.
/// The password can be overridden through the Seed__DemoPassword environment variable.
/// </summary>
public static class DbInitializer
{
    public const string DefaultDemoPassword = "TaxiPark2026!";

    public static async Task InitializeAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<AppDbContext>();
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var password = Environment.GetEnvironmentVariable("Seed__DemoPassword") ?? DefaultDemoPassword;

        foreach (var role in RoleNames.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var result = await roleManager.CreateAsync(new IdentityRole<Guid>(role));
                EnsureSucceeded(result, $"role '{role}'");
            }
        }

        await EnsureUserAsync(userManager, "admin@taxipark.local", "Администратор", "+7 900 000-00-00", password, RoleNames.Admin);
        await EnsureUserAsync(userManager, "support@taxipark.local", "Служба поддержки", "+7 900 000-00-05", password, RoleNames.Support);
        await EnsureUserAsync(userManager, "customer@taxipark.local", "Ольга Кузнецова", "+7 900 000-00-04", password, RoleNames.Customer);

        var driver1 = await EnsureUserAsync(userManager, "driver1@taxipark.local", "Иван Петров", "+7 900 000-00-01", password, RoleNames.Driver);
        var driver2 = await EnsureUserAsync(userManager, "driver2@taxipark.local", "Сергей Смирнов", "+7 900 000-00-02", password, RoleNames.Driver);

        var car1 = await EnsureCarAsync(db, "А001АА 64", "Lada Vesta", "Белый", 2022);
        var car2 = await EnsureCarAsync(db, "В002ВВ 64", "Lada Granta", "Синий", 2021);

        await EnsureTariffAsync(db, "Стандарт", 100m, 20m);
        await EnsureTariffAsync(db, "Комфорт", 150m, 25m);

        await EnsureDriverAsync(db, driver1, car1);
        await EnsureDriverAsync(db, driver2, car2);

        await EnsureSettingsAsync(db);
        await EnsureLedgerAccountsAsync(db);

        await db.SaveChangesAsync();
    }

    private static async Task<ApplicationUser> EnsureUserAsync(
        UserManager<ApplicationUser> userManager,
        string email,
        string fullName,
        string phone,
        string password,
        string role)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                PhoneNumber = phone,
                PhoneNumberConfirmed = true,
                FullName = fullName,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };

            var createResult = await userManager.CreateAsync(user, password);
            EnsureSucceeded(createResult, $"user '{email}'");
        }

        if (!await userManager.IsInRoleAsync(user, role))
        {
            var roleResult = await userManager.AddToRoleAsync(user, role);
            EnsureSucceeded(roleResult, $"role '{role}' for '{email}'");
        }

        return user;
    }

    private static async Task<Car> EnsureCarAsync(
        AppDbContext db,
        string plateNumber,
        string model,
        string color,
        int year)
    {
        var car = await db.Cars.FirstOrDefaultAsync(item => item.PlateNumber == plateNumber);
        if (car is not null)
        {
            return car;
        }

        car = new Car
        {
            PlateNumber = plateNumber,
            Model = model,
            Color = color,
            Year = year,
            IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        db.Cars.Add(car);
        await db.SaveChangesAsync();
        return car;
    }

    private static async Task EnsureTariffAsync(
        AppDbContext db,
        string name,
        decimal baseFee,
        decimal perKmRate)
    {
        if (await db.Tariffs.AnyAsync(item => item.Name == name))
        {
            return;
        }

        db.Tariffs.Add(new Tariff
        {
            Name = name,
            BaseFee = baseFee,
            PerKmRate = perKmRate,
            IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
    }

    private static async Task EnsureDriverAsync(
        AppDbContext db,
        ApplicationUser user,
        Car car)
    {
        var driver = await db.Drivers
            .Include(item => item.Car)
            .FirstOrDefaultAsync(item => item.UserId == user.Id);
        if (driver is null)
        {
            driver = new Driver
            {
                UserId = user.Id,
                CarId = car.Id,
                IsActive = true,
                IsOnline = false,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            db.Drivers.Add(driver);
            await db.SaveChangesAsync();
        }

        if (driver.Car is { IsActive: false })
        {
            driver.CarId = null;
        }

        if (driver.CarId is null && car.IsActive)
        {
            driver.CarId = car.Id;
        }

        if (car.DriverId != driver.Id)
        {
            car.DriverId = driver.Id;
        }

        await db.SaveChangesAsync();
    }

    private static async Task EnsureSettingsAsync(AppDbContext db)
    {
        var existing = await db.SystemSettings.Select(setting => setting.Key).ToListAsync();
        var existingSet = existing.ToHashSet(StringComparer.Ordinal);

        foreach (var pair in SettingsDefaults.Values)
        {
            if (existingSet.Contains(pair.Key))
            {
                continue;
            }

            db.SystemSettings.Add(new SystemSetting
            {
                Key = pair.Key,
                Value = pair.Value.Value,
                Description = pair.Value.Description,
                UpdatedAtUtc = DateTimeOffset.UtcNow
            });
        }

        if (!existingSet.Contains(SettingsKeys.CityBoundaryGeoJson))
        {
            var geoJson = await ReadEmbeddedVolskBoundaryAsync();
            db.SystemSettings.Add(new SystemSetting
            {
                Key = SettingsKeys.CityBoundaryGeoJson,
                Value = geoJson,
                Description = "Граница зоны обслуживания Вольск (GeoJSON)",
                UpdatedAtUtc = DateTimeOffset.UtcNow
            });
        }
    }

    private static async Task EnsureLedgerAccountsAsync(AppDbContext db)
    {
        var globalAccounts = new[]
        {
            (LedgerAccountCodes.BankClearing, "Банковский клиринг"),
            (LedgerAccountCodes.Escrow, "Escrow клиентских средств"),
            (LedgerAccountCodes.ChargeClearing, "Замороженные удержания"),
            (LedgerAccountCodes.OrganizationRevenue, "Выручка организации"),
            (LedgerAccountCodes.PayoutClearing, "Выплаты в обработке"),
            (LedgerAccountCodes.PspFee, "Комиссия эквайринга")
        };

        var existing = await db.LedgerAccounts.Select(account => account.Code).ToListAsync();
        var existingSet = existing.ToHashSet(StringComparer.Ordinal);

        foreach (var account in globalAccounts)
        {
            if (!existingSet.Contains(account.Item1))
            {
                db.LedgerAccounts.Add(new LedgerAccount
                {
                    Code = account.Item1,
                    Name = account.Item2
                });
            }
        }

        var drivers = await db.Drivers.Select(driver => driver.Id).ToListAsync();
        foreach (var driverId in drivers)
        {
            await EnsureDriverLedgerAsync(db, driverId);
        }
    }

    private static async Task EnsureDriverLedgerAsync(AppDbContext db, Guid driverId)
    {
        var code = LedgerAccountCodes.Driver(driverId);
        if (await db.LedgerAccounts.AnyAsync(account => account.Code == code))
        {
            return;
        }

        db.LedgerAccounts.Add(new LedgerAccount
        {
            Code = code,
            Name = "Рабочий баланс водителя",
            DriverId = driverId
        });
    }

    private static async Task<string> ReadEmbeddedVolskBoundaryAsync()
    {
        var assembly = typeof(DbInitializer).Assembly;
        await using var stream = assembly.GetManifestResourceStream("TaxiPark.Infrastructure.volsk-boundary.json")
            ?? throw new InvalidOperationException("Embedded Volsk boundary resource not found.");
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }

    private static void EnsureSucceeded(IdentityResult result, string what)
    {
        if (result.Succeeded)
        {
            return;
        }

        var errors = string.Join("; ", result.Errors.Select(error => error.Description));
        throw new InvalidOperationException($"Failed to seed {what}: {errors}");
    }
}
