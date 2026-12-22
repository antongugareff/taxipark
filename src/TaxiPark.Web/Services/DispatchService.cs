using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Abstractions;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Persistence;
using TaxiPark.Web.Hubs;

namespace TaxiPark.Web.Services;

public sealed class DispatchService
{
    private readonly AppDbContext _db;
    private readonly SettingsService _settings;
    private readonly CityService _city;
    private readonly OrderService _orders;
    private readonly ChargeService _charges;
    private readonly IDistanceCalculator _distanceCalculator;
    private readonly IRoadRoutingService _routing;
    private readonly IHubContext<TrackingHub> _hub;

    public DispatchService(
        AppDbContext db,
        SettingsService settings,
        CityService city,
        OrderService orders,
        ChargeService charges,
        IDistanceCalculator distanceCalculator,
        IRoadRoutingService routing,
        IHubContext<TrackingHub> hub)
    {
        _db = db;
        _settings = settings;
        _city = city;
        _orders = orders;
        _charges = charges;
        _distanceCalculator = distanceCalculator;
        _routing = routing;
        _hub = hub;
    }

    public async Task<DriverOffer?> GetPendingOfferForDriverAsync(Guid driverUserId)
    {
        var driverId = await _db.Drivers
            .Where(driver => driver.UserId == driverUserId)
            .Select(driver => (Guid?)driver.Id)
            .FirstOrDefaultAsync();
        if (driverId is null)
        {
            return null;
        }

        return await _db.DriverOffers
            .Include(offer => offer.Order)
            .ThenInclude(order => order.Tariff)
            .Include(offer => offer.Driver)
            .ThenInclude(driver => driver.Car)
            .Where(offer => offer.DriverId == driverId && offer.Status == OfferStatus.Pending)
            .OrderByDescending(offer => offer.OfferedAtUtc)
            .FirstOrDefaultAsync();
    }

    public async Task AcceptOfferAsync(Guid offerId, Guid driverUserId)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync();

        var offer = await _db.DriverOffers
            .Include(item => item.Order)
            .Include(item => item.Driver)
            .ThenInclude(driver => driver.Car)
            .FirstOrDefaultAsync(item => item.Id == offerId)
            ?? throw new InvalidOperationException("Оффер не найден.");

        if (offer.Driver.UserId != driverUserId)
        {
            throw new UnauthorizedAccessException("Этот оффер не вам.");
        }

        if (offer.Status != OfferStatus.Pending)
        {
            throw new InvalidOperationException("Оффер уже неактивен.");
        }

        if (offer.ExpiresAtUtc <= DateTimeOffset.UtcNow)
        {
            throw new InvalidOperationException("Время на принятие оффера истекло.");
        }

        var order = offer.Order;
        if (order.Status != OrderStatus.Searching)
        {
            throw new InvalidOperationException("Заказ уже не ищет водителя.");
        }

        if (!offer.Driver.IsOnline || !offer.Driver.IsActive || offer.Driver.Car is null || !offer.Driver.Car.IsActive)
        {
            throw new InvalidOperationException("Водитель больше не может принять заказ.");
        }

        var hasActiveOrder = await _db.Orders.AnyAsync(item =>
            item.AssignedDriverId == offer.DriverId &&
            OrderStatusRules.Active.Contains(item.Status));
        if (hasActiveOrder)
        {
            throw new InvalidOperationException("У водителя уже есть активный заказ.");
        }

        var now = DateTimeOffset.UtcNow;
        var lastPosition = await _db.DriverPositions
            .Where(item => item.DriverId == offer.DriverId)
            .OrderByDescending(item => item.RecordedAtUtc)
            .FirstOrDefaultAsync();

        offer.Status = OfferStatus.Accepted;
        offer.RespondedAtUtc = now;

        order.AssignedDriverId = offer.DriverId;
        order.AssignedCarId = offer.Driver.CarId;
        order.Status = OrderStatus.Accepted;
        order.AcceptedAtUtc = now;
        order.AcceptedLatitude = lastPosition?.Latitude;
        order.AcceptedLongitude = lastPosition?.Longitude;
        order.WaitForDriverUntilUtc = null;
        order.LastOfferResolvedAtUtc = null;
        order.SearchDeadlineAtUtc = null;

        order.StatusHistory.Add(new OrderStatusHistory
        {
            OrderId = order.Id,
            Status = OrderStatus.Accepted,
            ChangedAtUtc = now,
            ChangedByUserId = driverUserId,
            Comment = "Водитель принял заказ"
        });

        var otherOffers = await _db.DriverOffers
            .Where(item => item.OrderId == order.Id && item.Id != offer.Id && item.Status == OfferStatus.Pending)
            .ToListAsync();
        foreach (var other in otherOffers)
        {
            other.Status = OfferStatus.Revoked;
            other.RespondedAtUtc = now;
        }

        try
        {
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            throw new InvalidOperationException("Заказ уже принят другим водителем.");
        }

        await SendOfferChangedAsync(offer.DriverId, offer.Id, order.Id, OfferStatus.Accepted);
        await NotifyOrderAsync(order, driverUserId);
    }

    public async Task DeclineOfferAsync(Guid offerId, Guid driverUserId)
    {
        var offer = await _db.DriverOffers
            .Include(item => item.Order)
            .Include(item => item.Driver)
            .FirstOrDefaultAsync(item => item.Id == offerId)
            ?? throw new InvalidOperationException("Оффер не найден.");

        if (offer.Driver.UserId != driverUserId)
        {
            throw new UnauthorizedAccessException("Этот оффер не вам.");
        }

        if (offer.Status != OfferStatus.Pending)
        {
            throw new InvalidOperationException("Оффер уже неактивен.");
        }

        var now = DateTimeOffset.UtcNow;
        offer.Status = OfferStatus.Declined;
        offer.RespondedAtUtc = now;
        offer.Order.LastOfferResolvedAtUtc = now;
        await _db.SaveChangesAsync();
        await SendOfferChangedAsync(offer.DriverId, offer.Id, offer.OrderId, OfferStatus.Declined);
        await _hub.Clients.Group(TrackingHub.OrderGroup(offer.OrderId)).SendAsync("OrderStatusEvent", new
        {
            orderId = offer.OrderId,
            message = "Водитель отказался",
            durationMs = 1000
        });
    }

    public async Task RunCycleAsync()
    {
        var now = DateTimeOffset.UtcNow;

        await ExpireOffersAsync(now);
        await CancelExpiredPaymentsAsync(now);
        await CancelExpiredSearchAsync(now);
        await CancelCustomerNoShowsAsync(now);
        await _charges.FinalizeDueChargesAsync(now);
        await DispatchSearchingOrdersAsync(now);
    }

    private async Task ExpireOffersAsync(DateTimeOffset now)
    {
        var offers = await _db.DriverOffers
            .Include(offer => offer.Order)
            .Where(offer => offer.Status == OfferStatus.Pending && offer.ExpiresAtUtc <= now)
            .ToListAsync();

        foreach (var offer in offers)
        {
            offer.Status = OfferStatus.Expired;
            offer.RespondedAtUtc = now;
            offer.Order.LastOfferResolvedAtUtc = now;
        }

        if (offers.Count > 0)
        {
            await _db.SaveChangesAsync();
            foreach (var offer in offers)
            {
                await SendOfferChangedAsync(offer.DriverId, offer.Id, offer.OrderId, OfferStatus.Expired);
                await _hub.Clients.Group(TrackingHub.OrderGroup(offer.OrderId)).SendAsync("OrderStatusEvent", new
                {
                    orderId = offer.OrderId,
                    message = "Водитель не ответил",
                    durationMs = 1000
                });
            }
        }
    }

    private async Task CancelExpiredPaymentsAsync(DateTimeOffset now)
    {
        var expired = await _db.Orders
            .Where(order => order.Status == OrderStatus.AwaitingPayment &&
                order.PaymentDeadlineAtUtc != null &&
                order.PaymentDeadlineAtUtc <= now &&
                order.CustomerUserId != null)
            .Select(order => new { order.Id, CustomerId = order.CustomerUserId!.Value })
            .ToListAsync();

        foreach (var item in expired)
        {
            await _orders.CancelByCustomerAsync(item.Id, item.CustomerId);
        }
    }

    private async Task CancelExpiredSearchAsync(DateTimeOffset now)
    {
        var expired = await _db.Orders
            .Where(order => order.Status == OrderStatus.Searching &&
                order.SearchDeadlineAtUtc != null &&
                order.SearchDeadlineAtUtc <= now)
            .Select(order => order.Id)
            .ToListAsync();

        foreach (var orderId in expired)
        {
            await _orders.CancelNoDriverAsync(orderId, "Автоотмена: водитель не найден за отведённое время");
        }
    }

    private async Task CancelCustomerNoShowsAsync(DateTimeOffset now)
    {
        var noShows = await _db.Orders
            .Include(order => order.AssignedDriver)
            .Where(order => order.Status == OrderStatus.Arrived &&
                order.WaitPaidUntilUtc != null &&
                order.WaitPaidUntilUtc <= now)
            .ToListAsync();

        foreach (var order in noShows)
        {
            if (order.AssignedDriver is null)
            {
                continue;
            }

            await _orders.CancelCustomerNoShowAsync(order.Id, order.AssignedDriver.UserId);
        }
    }

    private async Task DispatchSearchingOrdersAsync(DateTimeOffset now)
    {
        var orders = await _db.Orders
            .Where(order => order.Status == OrderStatus.Searching)
            .OrderBy(order => order.CreatedAtUtc)
            .ToListAsync();

        foreach (var order in orders)
        {
            if (await _db.DriverOffers.AnyAsync(offer =>
                offer.OrderId == order.Id && offer.Status == OfferStatus.Pending))
            {
                continue;
            }

            if (order.SearchDeadlineAtUtc is not null && order.SearchDeadlineAtUtc <= now)
            {
                await _orders.CancelNoDriverAsync(order.Id, "Автоотмена: водитель не найден");
                continue;
            }

            await TryCreateOfferAsync(order, now);
        }
    }

    private async Task TryCreateOfferAsync(Order order, DateTimeOffset now)
    {
        var maxAgeSeconds = await _settings.GetIntAsync(SettingsKeys.OfferPositionMaxAgeSeconds);
        var offerSeconds = await _settings.GetIntAsync(SettingsKeys.OfferSeconds);
        var waitMinutes = await _settings.GetIntAsync(SettingsKeys.NoDriverWaitMinutes);

        var activeDriverIds = await _db.Orders
            .Where(item => item.AssignedDriverId != null && OrderStatusRules.Active.Contains(item.Status))
            .Select(item => item.AssignedDriverId!.Value)
            .ToListAsync();

        var pendingOfferDriverIds = await _db.DriverOffers
            .Where(offer => offer.Status == OfferStatus.Pending)
            .Select(offer => offer.DriverId)
            .ToListAsync();

        var roundDriverIds = await _db.DriverOffers
            .Where(offer => offer.OrderId == order.Id && offer.OfferRound == order.OfferRound)
            .Select(offer => offer.DriverId)
            .ToListAsync();

        var drivers = await _db.Drivers
            .Include(driver => driver.Car)
            .Where(driver => driver.IsOnline && driver.IsActive && driver.CarId != null)
            .ToListAsync();

        var candidates = new List<(Guid DriverId, Guid UserId, GeoPoint Position)>();
        foreach (var driver in drivers)
        {
            if (activeDriverIds.Contains(driver.Id) ||
                pendingOfferDriverIds.Contains(driver.Id) ||
                roundDriverIds.Contains(driver.Id) ||
                driver.Car is null ||
                !driver.Car.IsActive)
            {
                continue;
            }

            var position = await _db.DriverPositions
                .Where(item => item.DriverId == driver.Id)
                .OrderByDescending(item => item.RecordedAtUtc)
                .FirstOrDefaultAsync();
            if (position is null)
            {
                continue;
            }

            if ((now - position.RecordedAtUtc).TotalSeconds > maxAgeSeconds)
            {
                continue;
            }

            if (!await _city.IsInsideAsync(position.Latitude, position.Longitude))
            {
                continue;
            }

            candidates.Add((driver.Id, driver.UserId, new GeoPoint(position.Latitude, position.Longitude)));
        }

        var pickupPoint = new GeoPoint(order.PickupLatitude, order.PickupLongitude);
        var table = await _routing.GetTableAsync(pickupPoint, candidates.Select(candidate => candidate.Position).ToList());
        OfferCandidate? best = null;
        for (var index = 0; index < candidates.Count; index++)
        {
            var candidate = candidates[index];
            var distance = index < table.Count ? table[index].DistanceMeters : double.MaxValue;
            if (best is null || distance < best.Distance)
            {
                best = new OfferCandidate(candidate.DriverId, candidate.UserId, distance);
            }
        }

        if (best is null)
        {
            if (order.WaitForDriverUntilUtc is null)
            {
                order.WaitForDriverUntilUtc = now.AddMinutes(waitMinutes);
                await _db.SaveChangesAsync();
                await NotifyOrderAsync(order);
            }

            return;
        }

        var offer = new DriverOffer
        {
            OrderId = order.Id,
            DriverId = best.DriverId,
            OfferRound = order.OfferRound,
            OfferedPrice = order.TotalPrice,
            DistanceToPickupMeters = best.Distance,
            Status = OfferStatus.Pending,
            OfferedAtUtc = now,
            ExpiresAtUtc = now.AddSeconds(offerSeconds)
        };

        order.WaitForDriverUntilUtc = null;
        order.LastOfferResolvedAtUtc = null;
        _db.DriverOffers.Add(offer);
        await _db.SaveChangesAsync();
        await SendOfferChangedAsync(best.DriverId, offer.Id, order.Id, OfferStatus.Pending);
        await NotifyOrderAsync(order);
    }

    private async Task SendOfferChangedAsync(Guid driverId, Guid offerId, Guid orderId, OfferStatus status)
    {
        await _hub.Clients.Group(TrackingHub.DriverGroup(driverId)).SendAsync("OfferChanged", new
        {
            offerId,
            orderId,
            status = status.ToString()
        });
    }

    private async Task NotifyOrderAsync(Order order, Guid? actorUserId = null)
    {
        var payload = new
        {
            orderId = order.Id,
            status = order.Status.ToString(),
            assignedDriverId = order.AssignedDriverId,
            boostAmount = order.BoostAmount,
            totalPrice = order.TotalPrice
        };

        await _hub.Clients.Group(TrackingHub.OrderGroup(order.Id)).SendAsync("OrderChanged", payload);
        await _hub.Clients.Group("staff").SendAsync("OrderChanged", payload);
        if (order.AssignedDriverId is not null)
        {
            await _hub.Clients.Group(TrackingHub.DriverGroup(order.AssignedDriverId.Value)).SendAsync("OrderChanged", payload);
        }
    }

    private sealed record OfferCandidate(Guid DriverId, Guid UserId, double Distance);
}
