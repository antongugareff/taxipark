using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Persistence;
using TaxiPark.Web.Hubs;

namespace TaxiPark.Web.Services;

public sealed class TrackingService
{
    private readonly AppDbContext _db;
    private readonly IHubContext<TrackingHub> _hub;

    public TrackingService(AppDbContext db, IHubContext<TrackingHub> hub)
    {
        _db = db;
        _hub = hub;
    }

    public async Task<DriverPosition> AddPositionAsync(
        Guid driverUserId,
        PositionInput input,
        DriverPositionSource source)
    {
        var point = new GeoPoint(input.Latitude, input.Longitude);

        var driver = await _db.Drivers
            .Include(item => item.Car)
            .FirstOrDefaultAsync(item => item.UserId == driverUserId)
            ?? throw new InvalidOperationException("Профиль водителя не найден.");

        if (!driver.IsOnline)
        {
            throw new InvalidOperationException("Водитель не на линии.");
        }

        var activeOrder = await _db.Orders
            .Where(order => order.AssignedDriverId == driver.Id &&
                OrderStatusRules.Active.Contains(order.Status))
            .OrderByDescending(order => order.CreatedAtUtc)
            .FirstOrDefaultAsync();

        var activeTrip = await _db.Trips
            .Where(trip => trip.DriverId == driver.Id && trip.Order.Status == OrderStatus.InProgress)
            .OrderByDescending(trip => trip.StartedAtUtc)
            .FirstOrDefaultAsync();

        var now = DateTimeOffset.UtcNow;
        var position = new DriverPosition
        {
            DriverId = driver.Id,
            TripId = activeTrip?.Id,
            Latitude = point.Latitude,
            Longitude = point.Longitude,
            AccuracyMeters = input.AccuracyMeters,
            SpeedKmh = input.SpeedKmh,
            HeadingDegrees = input.HeadingDegrees,
            RecordedAtUtc = input.RecordedAtUtc ?? now,
            ReceivedAtUtc = now,
            Source = source
        };

        _db.DriverPositions.Add(position);
        await _db.SaveChangesAsync();

        var user = await _db.Users.FirstOrDefaultAsync(item => item.Id == driver.UserId);
        var payload = new
        {
            driverId = driver.Id,
            fullName = user?.FullName ?? "Водитель",
            carModel = driver.Car?.Model ?? "—",
            plateNumber = driver.Car?.PlateNumber ?? "—",
            latitude = position.Latitude,
            longitude = position.Longitude,
            recordedAtUtc = position.RecordedAtUtc,
            orderId = activeOrder?.Id
        };

        await _hub.Clients.Group("staff").SendAsync("DriverPositionUpdated", payload);
        if (activeOrder is not null)
        {
            await _hub.Clients.Group(TrackingHub.OrderGroup(activeOrder.Id))
                .SendAsync("DriverPositionUpdated", payload);
        }

        return position;
    }

    public async Task<IReadOnlyList<DriverOnMapInfo>> GetLatestPositionsAsync()
    {
        var drivers = await _db.Drivers
            .Include(driver => driver.Car)
            .Where(driver => driver.IsOnline && driver.IsActive)
            .ToListAsync();

        var userIds = drivers.Select(driver => driver.UserId).ToList();
        var names = await _db.Users
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.FullName);

        var result = new List<DriverOnMapInfo>();
        foreach (var driver in drivers)
        {
            var position = await _db.DriverPositions
                .Where(item => item.DriverId == driver.Id)
                .OrderByDescending(item => item.RecordedAtUtc)
                .FirstOrDefaultAsync();

            if (position is null)
            {
                continue;
            }

            result.Add(new DriverOnMapInfo(
                driver.Id,
                names.GetValueOrDefault(driver.UserId, "Водитель"),
                driver.Car?.Model ?? "—",
                driver.Car?.PlateNumber ?? "—",
                position.Latitude,
                position.Longitude,
                position.RecordedAtUtc));
        }

        return result;
    }

    public async Task<DriverOnMapInfo?> GetOrderDriverPositionAsync(Guid orderId)
    {
        var order = await _db.Orders
            .Include(item => item.AssignedDriver!)
            .ThenInclude(driver => driver.Car)
            .Include(item => item.AssignedCar)
            .FirstOrDefaultAsync(item => item.Id == orderId);

        var driver = order?.AssignedDriver;
        if (driver is null)
        {
            return null;
        }

        var car = order?.AssignedCar ?? driver.Car;

        var position = await _db.DriverPositions
            .Where(item => item.DriverId == driver.Id)
            .OrderByDescending(item => item.RecordedAtUtc)
            .FirstOrDefaultAsync();

        if (position is null)
        {
            return null;
        }

        var user = await _db.Users.FirstOrDefaultAsync(item => item.Id == driver.UserId);

        return new DriverOnMapInfo(
            driver.Id,
            user?.FullName ?? "Водитель",
            car?.Model ?? "—",
            car?.PlateNumber ?? "—",
            position.Latitude,
            position.Longitude,
            position.RecordedAtUtc);
    }
}

public sealed record PositionInput(
    double Latitude,
    double Longitude,
    float? AccuracyMeters = null,
    float? SpeedKmh = null,
    float? HeadingDegrees = null,
    DateTimeOffset? RecordedAtUtc = null);

public sealed record DriverOnMapInfo(
    Guid DriverId,
    string FullName,
    string CarModel,
    string PlateNumber,
    double Latitude,
    double Longitude,
    DateTimeOffset RecordedAtUtc);
