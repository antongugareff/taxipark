using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Abstractions;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Persistence;

namespace TaxiPark.Web.Services;

public sealed class OrderService
{
    private readonly AppDbContext _db;
    private readonly IDistanceCalculator _distanceCalculator;

    public OrderService(AppDbContext db, IDistanceCalculator distanceCalculator)
    {
        _db = db;
        _distanceCalculator = distanceCalculator;
    }

    public Task<List<Order>> GetCustomerOrdersAsync(Guid customerUserId)
        => _db.Orders
            .Include(order => order.Tariff)
            .Include(order => order.AssignedDriver!)
            .ThenInclude(driver => driver.Car)
            .Include(order => order.Trip)
            .Where(order => order.CustomerUserId == customerUserId)
            .OrderByDescending(order => order.CreatedAtUtc)
            .ToListAsync();

    public Task<List<Order>> GetActiveOrdersAsync()
        => _db.Orders
            .Include(order => order.Tariff)
            .Include(order => order.AssignedDriver!)
            .ThenInclude(driver => driver.Car)
            .Include(order => order.Trip)
            .Where(order => order.Status != OrderStatus.Completed && order.Status != OrderStatus.Cancelled)
            .OrderBy(order => order.CreatedAtUtc)
            .ToListAsync();

    public Task<List<Tariff>> GetActiveTariffsAsync()
        => _db.Tariffs
            .Where(tariff => tariff.IsActive)
            .OrderBy(tariff => tariff.BaseFee)
            .ToListAsync();

    public Task<List<Order>> GetRecentOrdersAsync(int take = 30)
        => _db.Orders
            .Include(order => order.Tariff)
            .Include(order => order.AssignedDriver!)
            .ThenInclude(driver => driver.Car)
            .Include(order => order.Trip)
            .OrderByDescending(order => order.CreatedAtUtc)
            .Take(take)
            .ToListAsync();

    public Task<Order?> GetOrderAsync(Guid orderId)
        => _db.Orders
            .Include(order => order.Tariff)
            .Include(order => order.AssignedDriver!)
            .ThenInclude(driver => driver.Car)
            .Include(order => order.Trip)
            .Include(order => order.StatusHistory)
            .FirstOrDefaultAsync(order => order.Id == orderId);

    public async Task<Order?> GetDriverActiveOrderAsync(Guid driverUserId)
    {
        var driverId = await _db.Drivers
            .Where(driver => driver.UserId == driverUserId)
            .Select(driver => (Guid?)driver.Id)
            .FirstOrDefaultAsync();

        if (driverId is null)
        {
            return null;
        }

        return await _db.Orders
            .Include(order => order.Tariff)
            .Include(order => order.AssignedDriver!)
            .ThenInclude(driver => driver.Car)
            .Include(order => order.Trip)
            .Where(order => order.AssignedDriverId == driverId && OrderStatusRules.Active.Contains(order.Status))
            .OrderByDescending(order => order.CreatedAtUtc)
            .FirstOrDefaultAsync();
    }

    public async Task<Order> CreateOrderAsync(CreateOrderCommand command)
    {
        var tariff = await _db.Tariffs.FirstOrDefaultAsync(item => item.Id == command.TariffId && item.IsActive)
            ?? throw new InvalidOperationException("Тариф не найден или неактивен.");

        var pickup = new GeoPoint(command.PickupLatitude, command.PickupLongitude);
        var dropoff = new GeoPoint(command.DropoffLatitude, command.DropoffLongitude);

        var estimatedDistance = _distanceCalculator.Calculate(pickup, dropoff, DistanceMethod.Haversine);
        var estimatedDistanceMeters = (int)Math.Round(estimatedDistance, MidpointRounding.AwayFromZero);
        var estimatedPrice = FareCalculator.Calculate(tariff.BaseFee, tariff.PerKmRate, estimatedDistance);

        var order = new Order
        {
            CreatedByUserId = command.CreatedByUserId,
            CustomerUserId = command.CustomerUserId,
            CustomerName = command.CustomerName,
            CustomerPhone = command.CustomerPhone,
            TariffId = tariff.Id,
            TariffBaseFee = tariff.BaseFee,
            TariffPerKmRate = tariff.PerKmRate,
            PickupLatitude = pickup.Latitude,
            PickupLongitude = pickup.Longitude,
            PickupAddress = command.PickupAddress,
            DropoffLatitude = dropoff.Latitude,
            DropoffLongitude = dropoff.Longitude,
            DropoffAddress = command.DropoffAddress,
            Status = OrderStatus.New,
            EstimatedDistanceMeters = estimatedDistanceMeters,
            EstimatedPrice = estimatedPrice,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        order.StatusHistory.Add(new OrderStatusHistory
        {
            OrderId = order.Id,
            Status = OrderStatus.New,
            ChangedAtUtc = order.CreatedAtUtc,
            ChangedByUserId = command.CreatedByUserId,
            Comment = "Заказ создан"
        });

        _db.Orders.Add(order);
        await _db.SaveChangesAsync();
        return order;
    }

    public async Task<IReadOnlyList<NearestDriverInfo>> GetNearestDriversAsync(Guid orderId)
    {
        var order = await _db.Orders.FirstOrDefaultAsync(item => item.Id == orderId)
            ?? throw new InvalidOperationException("Заказ не найден.");

        var busyDriverIds = await _db.Orders
            .Where(item => item.AssignedDriverId != null && OrderStatusRules.Active.Contains(item.Status))
            .Select(item => item.AssignedDriverId!.Value)
            .ToListAsync();

        var drivers = await _db.Drivers
            .Include(driver => driver.Car)
            .Where(driver =>
                driver.IsOnline &&
                driver.IsActive &&
                driver.CarId != null &&
                !busyDriverIds.Contains(driver.Id))
            .ToListAsync();

        var userIds = drivers.Select(driver => driver.UserId).ToList();
        var names = await _db.Users
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.FullName);

        var result = new List<NearestDriverInfo>();
        var pickup = new GeoPoint(order.PickupLatitude, order.PickupLongitude);

        foreach (var driver in drivers)
        {
            var position = await _db.DriverPositions
                .Where(item => item.DriverId == driver.Id)
                .OrderByDescending(item => item.RecordedAtUtc)
                .FirstOrDefaultAsync();

            double? distance = position is null
                ? null
                : _distanceCalculator.Calculate(
                    pickup,
                    new GeoPoint(position.Latitude, position.Longitude),
                    DistanceMethod.Haversine);

            result.Add(new NearestDriverInfo(
                driver.Id,
                names.GetValueOrDefault(driver.UserId, "Водитель"),
                driver.Car?.Model ?? "—",
                driver.Car?.PlateNumber ?? "—",
                distance,
                position?.Latitude,
                position?.Longitude));
        }

        return result
            .OrderBy(item => item.DistanceMeters ?? double.MaxValue)
            .Take(10)
            .ToList();
    }

    public async Task AssignDriverAsync(Guid orderId, Guid driverId, Guid changedByUserId)
    {
        var order = await _db.Orders.FirstOrDefaultAsync(item => item.Id == orderId)
            ?? throw new InvalidOperationException("Заказ не найден.");

        if (order.Status != OrderStatus.New)
        {
            throw new InvalidOperationException("Назначить водителя можно только на новый заказ.");
        }

        var driver = await _db.Drivers
            .Include(item => item.Car)
            .FirstOrDefaultAsync(item => item.Id == driverId)
            ?? throw new InvalidOperationException("Водитель не найден.");

        if (!driver.IsActive || !driver.IsOnline || driver.CarId is null || driver.Car is null || !driver.Car.IsActive)
        {
            throw new InvalidOperationException("Водитель недоступен: должен быть на линии и с активным автомобилем.");
        }

        var driverIsBusy = await _db.Orders.AnyAsync(item =>
            item.AssignedDriverId == driverId && OrderStatusRules.Active.Contains(item.Status));

        if (driverIsBusy)
        {
            throw new InvalidOperationException("У водителя уже есть активный заказ.");
        }

        order.AssignedDriverId = driverId;
        order.AssignedAtUtc = DateTimeOffset.UtcNow;
        order.Status = OrderStatus.Assigned;

        order.StatusHistory.Add(new OrderStatusHistory
        {
            OrderId = order.Id,
            Status = OrderStatus.Assigned,
            ChangedAtUtc = order.AssignedAtUtc.Value,
            ChangedByUserId = changedByUserId,
            Comment = "Назначен водитель"
        });

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException("Водитель уже назначен на другой активный заказ.");
        }
    }

    public async Task CancelOrderAsync(Guid orderId, Guid actorUserId, bool allowAnyBeforeStart, string? reason)
    {
        var order = await _db.Orders.FirstOrDefaultAsync(item => item.Id == orderId)
            ?? throw new InvalidOperationException("Заказ не найден.");

        if (!allowAnyBeforeStart && order.CustomerUserId != actorUserId)
        {
            throw new UnauthorizedAccessException("Это не ваш заказ.");
        }

        if (order.Status is OrderStatus.InProgress or OrderStatus.Completed or OrderStatus.Cancelled)
        {
            throw new InvalidOperationException("Этот заказ уже нельзя отменить.");
        }

        var now = DateTimeOffset.UtcNow;
        order.Status = OrderStatus.Cancelled;
        order.CancelledAtUtc = now;
        order.CancellationReason = reason;

        order.StatusHistory.Add(new OrderStatusHistory
        {
            OrderId = order.Id,
            Status = OrderStatus.Cancelled,
            ChangedAtUtc = now,
            ChangedByUserId = actorUserId,
            Comment = reason
        });

        await _db.SaveChangesAsync();
    }

    public async Task MarkEnRouteAsync(Guid orderId, Guid driverUserId)
    {
        var order = await GetDriverOrderAsync(orderId, driverUserId);

        if (order.Status != OrderStatus.Assigned)
        {
            throw new InvalidOperationException("Отметить выезд можно только для назначенного заказа.");
        }

        await ChangeStatusAsync(order, OrderStatus.DriverEnRoute, driverUserId, "Водитель выехал к клиенту");
    }

    public async Task MarkArrivedAsync(Guid orderId, Guid driverUserId)
    {
        var order = await GetDriverOrderAsync(orderId, driverUserId);

        if (order.Status is not (OrderStatus.Assigned or OrderStatus.DriverEnRoute))
        {
            throw new InvalidOperationException("Отметить прибытие можно только для заказа в пути к клиенту.");
        }

        await ChangeStatusAsync(order, OrderStatus.Arrived, driverUserId, "Водитель прибыл");
    }

    public async Task StartTripAsync(Guid orderId, Guid driverUserId)
    {
        var order = await GetDriverOrderAsync(orderId, driverUserId);

        if (order.Status is not (OrderStatus.Assigned or OrderStatus.DriverEnRoute or OrderStatus.Arrived))
        {
            throw new InvalidOperationException("Начать поездку можно только после назначения и прибытия.");
        }

        if (order.Trip is not null)
        {
            throw new InvalidOperationException("Поездка по этому заказу уже существует.");
        }

        var driver = await _db.Drivers
            .Include(item => item.Car)
            .FirstAsync(item => item.UserId == driverUserId);

        if (driver.CarId is null)
        {
            throw new InvalidOperationException("У водителя не назначен автомобиль.");
        }

        var lastPosition = await _db.DriverPositions
            .Where(item => item.DriverId == driver.Id)
            .OrderByDescending(item => item.RecordedAtUtc)
            .FirstOrDefaultAsync();

        var now = DateTimeOffset.UtcNow;
        var trip = new Trip
        {
            OrderId = order.Id,
            DriverId = driver.Id,
            CarId = driver.CarId.Value,
            StartedAtUtc = now,
            StartLatitude = lastPosition?.Latitude ?? order.PickupLatitude,
            StartLongitude = lastPosition?.Longitude ?? order.PickupLongitude
        };

        _db.Trips.Add(trip);
        order.Trip = trip;
        order.Status = OrderStatus.InProgress;
        order.StatusHistory.Add(new OrderStatusHistory
        {
            OrderId = order.Id,
            Status = OrderStatus.InProgress,
            ChangedAtUtc = now,
            ChangedByUserId = driverUserId,
            Comment = "Поездка начата"
        });

        await _db.SaveChangesAsync();
    }

    public async Task CompleteTripAsync(Guid orderId, Guid driverUserId)
    {
        var order = await GetDriverOrderAsync(orderId, driverUserId);

        if (order.Status != OrderStatus.InProgress || order.Trip is null)
        {
            throw new InvalidOperationException("Завершить можно только начатую поездку.");
        }

        var positions = await _db.DriverPositions
            .Where(item => item.TripId == order.Trip.Id)
            .OrderBy(item => item.RecordedAtUtc)
            .Select(item => new { item.Latitude, item.Longitude })
            .ToListAsync();

        var points = positions.Select(item => new GeoPoint(item.Latitude, item.Longitude)).ToList();
        var trackDistance = points.Count >= 2 ? _distanceCalculator.CalculateTrack(points) : 0d;

        var finalDistance = (int)Math.Round(trackDistance, MidpointRounding.AwayFromZero);
        if (finalDistance <= 0)
        {
            finalDistance = order.EstimatedDistanceMeters;
        }

        var finalPrice = FareCalculator.Calculate(order.TariffBaseFee, order.TariffPerKmRate, finalDistance);
        var now = DateTimeOffset.UtcNow;

        order.Trip.CompletedAtUtc = now;
        order.Trip.DistanceMeters = finalDistance;
        if (positions.Count > 0)
        {
            order.Trip.EndLatitude = positions[^1].Latitude;
            order.Trip.EndLongitude = positions[^1].Longitude;
        }

        order.FinalDistanceMeters = finalDistance;
        order.FinalPrice = finalPrice;
        order.Status = OrderStatus.Completed;
        order.StatusHistory.Add(new OrderStatusHistory
        {
            OrderId = order.Id,
            Status = OrderStatus.Completed,
            ChangedAtUtc = now,
            ChangedByUserId = driverUserId,
            Comment = "Поездка завершена"
        });

        await _db.SaveChangesAsync();
    }

    private async Task<Order> GetDriverOrderAsync(Guid orderId, Guid driverUserId)
    {
        var order = await _db.Orders
            .Include(item => item.AssignedDriver)
            .Include(item => item.Trip)
            .FirstOrDefaultAsync(item => item.Id == orderId)
            ?? throw new InvalidOperationException("Заказ не найден.");

        if (order.AssignedDriver is null || order.AssignedDriver.UserId != driverUserId)
        {
            throw new UnauthorizedAccessException("Заказ не назначен этому водителю.");
        }

        return order;
    }

    private async Task ChangeStatusAsync(Order order, OrderStatus status, Guid changedByUserId, string comment)
    {
        order.Status = status;
        order.StatusHistory.Add(new OrderStatusHistory
        {
            OrderId = order.Id,
            Status = status,
            ChangedAtUtc = DateTimeOffset.UtcNow,
            ChangedByUserId = changedByUserId,
            Comment = comment
        });

        await _db.SaveChangesAsync();
    }
}

public sealed record CreateOrderCommand(
    Guid CreatedByUserId,
    Guid? CustomerUserId,
    string? CustomerName,
    string? CustomerPhone,
    Guid TariffId,
    double PickupLatitude,
    double PickupLongitude,
    string? PickupAddress,
    double DropoffLatitude,
    double DropoffLongitude,
    string? DropoffAddress);

public sealed record NearestDriverInfo(
    Guid DriverId,
    string FullName,
    string CarModel,
    string PlateNumber,
    double? DistanceMeters,
    double? Latitude,
    double? Longitude);
