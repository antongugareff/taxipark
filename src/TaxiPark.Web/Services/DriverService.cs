using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Persistence;

namespace TaxiPark.Web.Services;

public sealed class DriverService
{
    private readonly AppDbContext _db;

    public DriverService(AppDbContext db)
    {
        _db = db;
    }

    public Task<Driver?> GetDriverAsync(Guid driverUserId)
        => _db.Drivers
            .Include(driver => driver.Car)
            .FirstOrDefaultAsync(driver => driver.UserId == driverUserId);

    public Task<bool> HasAnyOnlineDriverAsync()
        => _db.Drivers.AnyAsync(driver => driver.IsOnline && driver.IsActive);

    public async Task<List<Car>> GetCarsAsync(Guid driverUserId)
    {
        var driver = await _db.Drivers.FirstOrDefaultAsync(item => item.UserId == driverUserId);
        if (driver is null)
        {
            return new List<Car>();
        }

        return await _db.Cars
            .Where(car => car.DriverId == driver.Id && car.IsActive)
            .OrderByDescending(car => car.Id == driver.CarId)
            .ThenBy(car => car.Model)
            .ThenBy(car => car.PlateNumber)
            .ToListAsync();
    }

    public async Task<Car> AddCarAsync(Guid driverUserId, string? plateNumber, string? model)
    {
        var driver = await _db.Drivers
            .Include(item => item.Car)
            .FirstOrDefaultAsync(item => item.UserId == driverUserId)
            ?? throw new InvalidOperationException("Профиль водителя не найден.");

        var normalizedModel = LadaModels.Normalize(model)
            ?? throw new InvalidOperationException("Выберите модель автомобиля из списка LADA.");
        var normalizedPlate = RussianPlate.Normalize(plateNumber)
            ?? throw new InvalidOperationException("Введите госномер в формате А123ВС 77 или А123ВС 777.");

        if (await _db.Cars.AnyAsync(car => car.PlateNumber == normalizedPlate))
        {
            throw new InvalidOperationException("Машина с таким госномером уже добавлена.");
        }

        var car = new Car
        {
            DriverId = driver.Id,
            PlateNumber = normalizedPlate,
            Model = normalizedModel,
            IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        _db.Cars.Add(car);

        if (driver.Car is null || !driver.Car.IsActive)
        {
            driver.CarId = car.Id;
        }

        await _db.SaveChangesAsync();
        return car;
    }

    public async Task SetActiveCarAsync(Guid driverUserId, Guid carId)
    {
        var driver = await _db.Drivers.FirstOrDefaultAsync(item => item.UserId == driverUserId)
            ?? throw new InvalidOperationException("Профиль водителя не найден.");

        if (await HasActiveOrderOrOfferAsync(driver.Id))
        {
            throw new InvalidOperationException("Нельзя сменить машину, пока есть активный заказ или предложение.");
        }

        var car = await _db.Cars.FirstOrDefaultAsync(item =>
            item.Id == carId && item.DriverId == driver.Id && item.IsActive)
            ?? throw new InvalidOperationException("Машина не найдена.");

        driver.CarId = car.Id;
        await _db.SaveChangesAsync();
    }

    public async Task RemoveCarAsync(Guid driverUserId, Guid carId)
    {
        var driver = await _db.Drivers.FirstOrDefaultAsync(item => item.UserId == driverUserId)
            ?? throw new InvalidOperationException("Профиль водителя не найден.");

        if (await HasActiveOrderOrOfferAsync(driver.Id))
        {
            throw new InvalidOperationException("Нельзя убрать машину, пока есть активный заказ или предложение.");
        }

        var car = await _db.Cars.FirstOrDefaultAsync(item =>
            item.Id == carId && item.DriverId == driver.Id && item.IsActive)
            ?? throw new InvalidOperationException("Машина не найдена.");

        var wasActive = driver.CarId == car.Id;
        car.IsActive = false;
        if (wasActive)
        {
            driver.CarId = null;
            driver.IsOnline = false;
        }

        await _db.SaveChangesAsync();
    }

    private async Task<bool> HasActiveOrderOrOfferAsync(Guid driverId)
    {
        var hasActiveOrder = await _db.Orders.AnyAsync(order =>
            order.AssignedDriverId == driverId && OrderStatusRules.Active.Contains(order.Status));
        if (hasActiveOrder)
        {
            return true;
        }

        return await _db.DriverOffers.AnyAsync(offer =>
            offer.DriverId == driverId && offer.Status == OfferStatus.Pending);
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
