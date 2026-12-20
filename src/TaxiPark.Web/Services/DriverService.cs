using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Persistence;

namespace TaxiPark.Web.Services;

public sealed class DriverService
{
    private readonly AppDbContext _db;
    private readonly CityService _city;

    public DriverService(AppDbContext db, CityService city)
    {
        _db = db;
        _city = city;
    }

    public Task<Driver?> GetDriverAsync(Guid driverUserId)
        => _db.Drivers
            .Include(driver => driver.Car)
            .FirstOrDefaultAsync(driver => driver.UserId == driverUserId);

    public async Task<bool> HasAnyOnlineDriverInCityAsync()
    {
        var drivers = await _db.Drivers
            .Where(driver => driver.IsOnline && driver.IsActive)
            .ToListAsync();

        foreach (var driver in drivers)
        {
            var position = await _db.DriverPositions
                .Where(item => item.DriverId == driver.Id)
                .OrderByDescending(item => item.RecordedAtUtc)
                .FirstOrDefaultAsync();
            if (position is not null && await _city.IsInsideAsync(position.Latitude, position.Longitude))
            {
                return true;
            }
        }

        return false;
    }

    public async Task<IReadOnlyList<DriverOption>> GetDriverOptionsAsync()
    {
        var drivers = await _db.Drivers
            .Include(driver => driver.Car)
            .OrderBy(driver => driver.CreatedAtUtc)
            .ToListAsync();

        var userIds = drivers.Select(driver => driver.UserId).ToList();
        var names = await _db.Users
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.FullName);

        return drivers
            .Select(driver => new DriverOption(
                driver.Id,
                driver.UserId,
                names.GetValueOrDefault(driver.UserId, "Водитель"),
                driver.Car?.Model ?? "—",
                driver.Car?.PlateNumber ?? "—",
                driver.IsOnline,
                driver.IsActive,
                driver.Car is not null && driver.Car.IsActive))
            .ToList();
    }

    public async Task SetOnlineAsync(Guid driverUserId, bool isOnline)
    {
        var driver = await _db.Drivers
            .Include(item => item.Car)
            .FirstOrDefaultAsync(item => item.UserId == driverUserId)
            ?? throw new InvalidOperationException("Профиль водителя не найден.");

        if (isOnline)
        {
            if (!driver.IsActive)
            {
                throw new InvalidOperationException("Учётная запись водителя отключена.");
            }

            if (driver.CarId is null || driver.Car is null || !driver.Car.IsActive)
            {
                throw new InvalidOperationException("Нельзя выйти на линию без активного автомобиля.");
            }
        }
        else
        {
            var hasActiveOrder = await _db.Orders.AnyAsync(order =>
                order.AssignedDriverId == driver.Id && OrderStatusRules.Active.Contains(order.Status));

            if (hasActiveOrder)
            {
                throw new InvalidOperationException("Нельзя уйти с линии, пока есть активный заказ.");
            }
        }

        driver.IsOnline = isOnline;
        await _db.SaveChangesAsync();
    }
}

public sealed record DriverOption(
    Guid DriverId,
    Guid UserId,
    string FullName,
    string CarModel,
    string PlateNumber,
    bool IsOnline,
    bool IsActive,
    bool HasCar);
