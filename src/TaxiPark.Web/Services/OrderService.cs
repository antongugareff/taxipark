using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using TaxiPark.Core.Abstractions;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Persistence;
using TaxiPark.Web.Helpers;
using TaxiPark.Web.Hubs;

namespace TaxiPark.Web.Services;

public sealed class OrderService
{
    private readonly AppDbContext _db;
    private readonly IDistanceCalculator _distanceCalculator;
    private readonly IRoadRoutingService _routing;
    private readonly SettingsService _settings;
    private readonly CityService _city;
    private readonly LedgerService _ledger;
    private readonly PaymentService _payments;
    private readonly ChargeService _charges;
    private readonly IHubContext<TrackingHub> _hub;

    public OrderService(
        AppDbContext db,
        IDistanceCalculator distanceCalculator,
        IRoadRoutingService routing,
        SettingsService settings,
        CityService city,
        LedgerService ledger,
        PaymentService payments,
        ChargeService charges,
        IHubContext<TrackingHub> hub)
    {
        _db = db;
        _distanceCalculator = distanceCalculator;
        _routing = routing;
        _settings = settings;
        _city = city;
        _ledger = ledger;
        _payments = payments;
        _charges = charges;
        _hub = hub;
    }

    public Task<List<Tariff>> GetActiveTariffsAsync()
        => _db.Tariffs.Where(tariff => tariff.IsActive).OrderBy(tariff => tariff.BaseFee).ToListAsync();

    public Task<List<Order>> GetCustomerOrdersAsync(Guid customerUserId)
        => _db.Orders
            .Include(order => order.Tariff)
            .Include(order => order.AssignedDriver!)
            .ThenInclude(driver => driver.Car)
            .Include(order => order.AssignedCar)
            .Include(order => order.Trip)
            .Include(order => order.Charges)
            .Where(order => order.CustomerUserId == customerUserId)
            .OrderByDescending(order => order.CreatedAtUtc)
            .ToListAsync();

    public Task<Order?> GetActiveCustomerOrderAsync(Guid customerUserId)
        => _db.Orders
            .Include(order => order.Tariff)
            .Include(order => order.AssignedDriver!)
            .ThenInclude(driver => driver.Car)
            .Include(order => order.AssignedCar)
            .Include(order => order.Trip)
            .Include(order => order.Payments)
            .Include(order => order.Charges)
            .Include(order => order.Offers)
            .Where(order => order.CustomerUserId == customerUserId && OrderStatusRules.CustomerActive.Contains(order.Status))
            .OrderByDescending(order => order.CreatedAtUtc)
            .FirstOrDefaultAsync();

    public Task<Order?> GetLastTerminalOrderAsync(Guid customerUserId, DateTimeOffset now)
    {
        var threshold = now.AddMinutes(-30);
        return _db.Orders
            .Include(order => order.Tariff)
            .Include(order => order.AssignedDriver!)
            .ThenInclude(driver => driver.Car)
            .Include(order => order.AssignedCar)
            .Include(order => order.Trip)
            .Where(order => order.CustomerUserId == customerUserId &&
                ((order.Status == OrderStatus.Completed &&
                  order.CompletedAtUtc != null && order.CompletedAtUtc >= threshold) ||
                 (order.Status == OrderStatus.Cancelled &&
                  order.CancelledAtUtc != null && order.CancelledAtUtc >= threshold)))
            .OrderByDescending(order => order.CompletedAtUtc ?? order.CancelledAtUtc)
            .FirstOrDefaultAsync();
    }

    public Task<List<Order>> GetRecentOrdersAsync(int take = 50)
        => _db.Orders
            .Include(order => order.Tariff)
            .Include(order => order.AssignedDriver!)
            .ThenInclude(driver => driver.Car)
            .Include(order => order.AssignedCar)
            .Include(order => order.Trip)
            .OrderByDescending(order => order.CreatedAtUtc)
            .Take(take)
            .ToListAsync();

    public Task<Order?> GetOrderAsync(Guid orderId)
        => _db.Orders
            .Include(order => order.Tariff)
            .Include(order => order.AssignedDriver!)
            .ThenInclude(driver => driver.Car)
            .Include(order => order.AssignedCar)
            .Include(order => order.Trip)
            .Include(order => order.Payments)
            .Include(order => order.Charges)
            .ThenInclude(charge => charge.Ticket)
            .Include(order => order.Tickets)
            .Include(order => order.Offers)
            .Include(order => order.Receipts)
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
            .Include(order => order.AssignedCar)
            .Include(order => order.Trip)
            .Include(order => order.Charges)
            .Where(order => order.AssignedDriverId == driverId &&
                OrderStatusRules.Active.Contains(order.Status))
            .OrderByDescending(order => order.CreatedAtUtc)
            .FirstOrDefaultAsync();
    }

    public async Task<Order> CreateOrderAsync(CreateOrderCommand command)
    {
        if (command.CustomerUserId == Guid.Empty)
        {
            throw new InvalidOperationException("Не указан клиент.");
        }

        if (string.IsNullOrWhiteSpace(command.PickupAddress) || string.IsNullOrWhiteSpace(command.DropoffAddress))
        {
            throw new InvalidOperationException("Адреса подачи и прибытия обязательны.");
        }

        if (command.Comment is { Length: > 200 })
        {
            throw new InvalidOperationException("Комментарий не должен быть длиннее 200 символов.");
        }

        var activeOrder = await _db.Orders.AnyAsync(order =>
            order.CustomerUserId == command.CustomerUserId &&
            OrderStatusRules.CustomerActive.Contains(order.Status));
        if (activeOrder)
        {
            throw new InvalidOperationException("У вас уже есть активный заказ.");
        }

        if (!await _city.IsInsideAsync(command.PickupLatitude, command.PickupLongitude) ||
            !await _city.IsInsideAsync(command.DropoffLatitude, command.DropoffLongitude))
        {
            throw new InvalidOperationException("Подача и прибытие должны находиться в пределах Вольска.");
        }

        var tariff = await _db.Tariffs.FirstOrDefaultAsync(item => item.Id == command.TariffId && item.IsActive)
            ?? throw new InvalidOperationException("Тариф не найден или неактивен.");

        var pickup = new GeoPoint(command.PickupLatitude, command.PickupLongitude);
        var dropoff = new GeoPoint(command.DropoffLatitude, command.DropoffLongitude);
        var route = await _routing.GetRouteAsync(pickup, dropoff);
        var estimatedDistance = route.DistanceMeters;
        var estimatedDistanceMeters = (int)Math.Round(estimatedDistance, MidpointRounding.AwayFromZero);
        if (estimatedDistanceMeters <= 0)
        {
            throw new InvalidOperationException("Подача и прибытие не могут совпадать.");
        }

        var basePrice = FareCalculator.Calculate(tariff.BaseFee, tariff.PerKmRate, estimatedDistance);
        var policy = await _settings.GetOrderPolicyAsync();
        var boost = FinancialRules.RoundMoney(command.BoostAmount);
        if (boost < 0m || boost % policy.BoostStep != 0m)
        {
            throw new InvalidOperationException($"Надбавка должна быть кратна {policy.BoostStep} ₽.");
        }

        var maxBoost = FinancialRules.CalculateBoostMax(basePrice, policy.BoostStep, policy.BoostMaxPercent);
        if (boost > maxBoost)
        {
            throw new InvalidOperationException($"Надбавка не может превышать {maxBoost:0.00} ₽.");
        }

        var now = DateTimeOffset.UtcNow;
        var paymentTimeout = await _settings.GetIntAsync(SettingsKeys.PaymentTimeoutMinutes);

        var order = new Order
        {
            CustomerUserId = command.CustomerUserId,
            CustomerName = command.CustomerName.Trim(),
            CustomerPhone = command.CustomerPhone.Trim(),
            PickupLatitude = pickup.Latitude,
            PickupLongitude = pickup.Longitude,
            PickupAddress = command.PickupAddress.Trim(),
            DropoffLatitude = dropoff.Latitude,
            DropoffLongitude = dropoff.Longitude,
            DropoffAddress = command.DropoffAddress.Trim(),
            TariffId = tariff.Id,
            TariffBaseFee = tariff.BaseFee,
            TariffPerKmRate = tariff.PerKmRate,
            Status = OrderStatus.AwaitingPayment,
            EstimatedDistanceMeters = estimatedDistanceMeters,
            EstimatedDurationMinutes = route.DurationSeconds.HasValue
                ? Math.Max(1, (int)Math.Ceiling(route.DurationSeconds.Value / 60d))
                : FinancialRules.CalculateEtaMinutes(estimatedDistanceMeters, policy.AverageSpeedKmh),
            RouteGeometryJson = RouteGeometry.Serialize(route.Points),
            RouteSource = route.IsFallback ? RouteSources.HaversineFallback : RouteSources.Osrm,
            BasePrice = basePrice,
            BoostAmount = boost,
            TotalPrice = basePrice + boost,
            Comment = string.IsNullOrWhiteSpace(command.Comment) ? null : command.Comment.Trim(),
            WaitFreeMinutes = policy.WaitFreeMinutes,
            WaitPaidMinutes = policy.WaitPaidMinutes,
            WaitInitialPercent = policy.WaitInitialPercent,
            WaitStepPercent = policy.WaitStepPercent,
            WaitMaxPercent = policy.WaitMaxPercent,
            AutoCancelMinutes = policy.AutoCancelMinutes,
            BoostStep = policy.BoostStep,
            BoostMaxPercent = policy.BoostMaxPercent,
            CancelDistanceThresholdPercent = policy.CancelDistanceThresholdPercent,
            CancelFeePercent = policy.CancelFeePercent,
            DriverSharePercent = policy.DriverSharePercent,
            AcquiringFeePercent = policy.AcquiringFeePercent,
            PaymentDeadlineAtUtc = now.AddMinutes(paymentTimeout),
            CreatedAtUtc = now
        };

        order.StatusHistory.Add(new OrderStatusHistory
        {
            OrderId = order.Id,
            Status = OrderStatus.AwaitingPayment,
            ChangedAtUtc = now,
            ChangedByUserId = command.CustomerUserId,
            Comment = "Заказ создан, ожидает оплаты"
        });

        _db.Orders.Add(order);
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException("Не удалось создать заказ: у вас уже есть активный заказ.");
        }

        return order;
    }

    public async Task<CheckoutInfo> CreateBoostCheckoutAsync(
        Guid orderId,
        Guid customerUserId,
        decimal increment,
        string returnUrl,
        string? webhookUrl)
    {
        var order = await _db.Orders
            .Include(item => item.Offers)
            .FirstOrDefaultAsync(item => item.Id == orderId)
            ?? throw new InvalidOperationException("Заказ не найден.");

        if (order.CustomerUserId != customerUserId)
        {
            throw new UnauthorizedAccessException("Это не ваш заказ.");
        }

        if (order.Status != OrderStatus.Searching)
        {
            throw new InvalidOperationException("Увеличить надбавку можно только пока идёт поиск водителя.");
        }

        if (order.Offers.Any(offer => offer.Status == OfferStatus.Pending))
        {
            throw new InvalidOperationException("Нельзя изменить цену, пока водитель рассматривает оффер.");
        }

        if (increment <= 0m || increment % order.BoostStep != 0m)
        {
            throw new InvalidOperationException($"Надбавка должна быть кратна {order.BoostStep} ₽.");
        }

        var maxBoost = FinancialRules.CalculateBoostMax(order.BasePrice, order.BoostStep, order.BoostMaxPercent);
        if (order.BoostAmount + increment > maxBoost)
        {
            throw new InvalidOperationException($"Максимальная надбавка — {maxBoost:0.00} ₽.");
        }

        return await _payments.CreateCheckoutAsync(order, PaymentPurpose.Boost, increment, returnUrl, webhookUrl);
    }

    public async Task RateAsync(Guid orderId, Guid customerUserId, int rating)
    {
        if (rating is < 1 or > 5)
        {
            throw new InvalidOperationException("Оценка должна быть от 1 до 5.");
        }

        var order = await _db.Orders.FirstOrDefaultAsync(item => item.Id == orderId)
            ?? throw new InvalidOperationException("Заказ не найден.");

        if (order.CustomerUserId != customerUserId)
        {
            throw new UnauthorizedAccessException("Этот заказ не относится к вам.");
        }

        if (order.Status != OrderStatus.Completed || order.CompletedAtUtc is null)
        {
            throw new InvalidOperationException("Оценить можно только завершённую поездку.");
        }

        if (order.CustomerRating is not null)
        {
            throw new InvalidOperationException("Оценка уже поставлена.");
        }

        if (DateTimeOffset.UtcNow > order.CompletedAtUtc.Value.AddHours(12))
        {
            throw new InvalidOperationException("Срок оценки истёк.");
        }

        order.CustomerRating = rating;
        order.RatedAtUtc = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();
    }

    public async Task SaveAsync()
    {
        await _db.SaveChangesAsync();
    }

    public async Task SaveCommentAsync(Order order)
    {
        await _db.SaveChangesAsync();
    }

    public async Task AddTipAsync(Guid orderId, Guid customerUserId, decimal amount)
    {
        var order = await _db.Orders
            .Include(item => item.AssignedDriver)
            .FirstOrDefaultAsync(item => item.Id == orderId)
            ?? throw new InvalidOperationException("Заказ не найден.");

        if (order.CustomerUserId != customerUserId)
        {
            throw new UnauthorizedAccessException("Это не ваш заказ.");
        }

        if (order.Status != OrderStatus.Completed || order.AssignedDriverId is null || order.AssignedDriver is null)
        {
            throw new InvalidOperationException("Чаевые можно оставить только после завершения поездки.");
        }

        amount = FinancialRules.RoundMoney(amount);
        if (amount <= 0m)
        {
            throw new InvalidOperationException("Сумма чаевых должна быть больше нуля.");
        }

        await _payments.ChargeCardAsync(
            customerUserId,
            order,
            amount,
            PaymentPurpose.Tip,
            $"Чаевые водителю по заказу {order.Id:N}",
            new LedgerLeg(
                LedgerAccountCodes.Driver(order.AssignedDriverId.Value),
                0m,
                amount,
                "Рабочий баланс водителя",
                order.AssignedDriverId,
                order.Id));
    }

    public async Task MarkEnRouteAsync(Guid orderId, Guid driverUserId)
    {
        var order = await GetDriverOrderAsync(orderId, driverUserId);
        if (order.Status != OrderStatus.Accepted)
        {
            throw new InvalidOperationException("Выехать можно только по принятому заказу.");
        }

        order.Status = OrderStatus.DriverEnRoute;
        order.DriverEnRouteAtUtc = DateTimeOffset.UtcNow;
        AddStatusHistory(order, OrderStatus.DriverEnRoute, driverUserId, "Водитель выехал к клиенту");
        await _db.SaveChangesAsync();
        await NotifyOrderAsync(order);
    }

    public async Task MarkArrivedAsync(Guid orderId, Guid driverUserId)
    {
        var order = await GetDriverOrderAsync(orderId, driverUserId);
        if (order.Status is not (OrderStatus.Accepted or OrderStatus.DriverEnRoute))
        {
            throw new InvalidOperationException("Прибытие можно отметить только для принятого заказа.");
        }

        var driver = await _db.Drivers.FirstOrDefaultAsync(item => item.UserId == driverUserId)
            ?? throw new InvalidOperationException("Профиль водителя не найден.");
        var lastPosition = await _db.DriverPositions
            .Where(item => item.DriverId == driver.Id)
            .OrderByDescending(item => item.RecordedAtUtc)
            .FirstOrDefaultAsync();

        if (lastPosition is not null)
        {
            var distance = _distanceCalculator.Calculate(
                new GeoPoint(lastPosition.Latitude, lastPosition.Longitude),
                new GeoPoint(order.PickupLatitude, order.PickupLongitude),
                DistanceMethod.Haversine);
            if (distance > 500d)
            {
                throw new InvalidOperationException("До точки подачи ещё больше 500 метров.");
            }
        }

        var now = DateTimeOffset.UtcNow;
        order.Status = OrderStatus.Arrived;
        order.ArrivedAtUtc = now;
        order.WaitStartedAtUtc = now;
        order.WaitFreeUntilUtc = now.AddMinutes(order.WaitFreeMinutes);
        order.WaitPaidUntilUtc = order.WaitFreeUntilUtc.Value.AddMinutes(order.WaitPaidMinutes);
        AddStatusHistory(order, OrderStatus.Arrived, driverUserId, "Водитель прибыл к клиенту");
        await _db.SaveChangesAsync();
        await NotifyOrderAsync(order);
    }

    public async Task StartTripAsync(Guid orderId, Guid driverUserId)
    {
        var order = await GetDriverOrderAsync(orderId, driverUserId);
        if (order.Status != OrderStatus.Arrived)
        {
            throw new InvalidOperationException("Начать поездку можно только после прибытия к клиенту.");
        }

        if (order.Trip is not null)
        {
            throw new InvalidOperationException("Поездка уже начата.");
        }

        var driver = await _db.Drivers
            .Include(item => item.Car)
            .FirstAsync(item => item.UserId == driverUserId);
        if (driver.CarId is null)
        {
            throw new InvalidOperationException("У водителя не назначен автомобиль.");
        }

        var now = DateTimeOffset.UtcNow;
        if (order.WaitStartedAtUtc is not null)
        {
            var waitFee = FinancialRules.CalculateWaitFee(
                order.TotalPrice,
                order.WaitStartedAtUtc.Value,
                now,
                order.WaitFreeMinutes,
                (int)order.WaitInitialPercent,
                (int)order.WaitStepPercent,
                (int)order.WaitMaxPercent);
            var waitMinutes = FinancialRules.GetWaitFeeMinutes(
                order.WaitStartedAtUtc.Value,
                now,
                order.WaitFreeMinutes);

            if (waitFee > 0m)
            {
                var finePolicy = await _settings.GetFinePolicyAsync();
                var charge = await _charges.CreateCustomerChargeFromCardAsync(
                    order,
                    ChargeType.CustomerWaitFee,
                    waitFee,
                    driver.Id,
                    100m,
                    now.AddHours(finePolicy.FreezeHours),
                    $"Платное ожидание {waitMinutes} мин.");
                order.WaitFeeAmount = waitFee;
                order.WaitFeeMinutes = waitMinutes;
            }
        }

        var lastPosition = await _db.DriverPositions
            .Where(item => item.DriverId == driver.Id)
            .OrderByDescending(item => item.RecordedAtUtc)
            .FirstOrDefaultAsync();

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
        AddStatusHistory(order, OrderStatus.InProgress, driverUserId, "Поездка начата");
        await _db.SaveChangesAsync();
        await NotifyOrderAsync(order);
    }

    public async Task CompleteTripAsync(Guid orderId, Guid driverUserId)
    {
        var order = await GetDriverOrderAsync(orderId, driverUserId);
        if (order.Status != OrderStatus.InProgress || order.Trip is null)
        {
            throw new InvalidOperationException("Завершить можно только начатую поездку.");
        }

        var now = DateTimeOffset.UtcNow;
        var tripDistance = await GetTripDistanceAsync(order.Trip);
        var finalDistance = (int)Math.Round(tripDistance, MidpointRounding.AwayFromZero);
        if (finalDistance <= 0)
        {
            finalDistance = order.EstimatedDistanceMeters;
        }

        order.Trip.CompletedAtUtc = now;
        order.Trip.DistanceMeters = finalDistance;
        order.FinalDistanceMeters = finalDistance;
        order.FinalPrice = order.TotalPrice;
        order.Status = OrderStatus.Completed;
        order.CompletedAtUtc = now;
        AddStatusHistory(order, OrderStatus.Completed, driverUserId, "Поездка завершена");

        await _payments.CaptureOrderPaymentsAsync(order.Id);
        await SettleCompletedOrderAsync(order);
        await _db.SaveChangesAsync();
        await NotifyOrderAsync(order);
    }

    public async Task CancelByCustomerAsync(Guid orderId, Guid customerUserId)
    {
        var order = await _db.Orders
            .Include(item => item.AssignedDriver)
            .Include(item => item.Trip)
            .Include(item => item.Offers)
            .FirstOrDefaultAsync(item => item.Id == orderId)
            ?? throw new InvalidOperationException("Заказ не найден.");

        if (order.CustomerUserId != customerUserId)
        {
            throw new UnauthorizedAccessException("Это не ваш заказ.");
        }

        if (order.Status is OrderStatus.Completed or OrderStatus.Cancelled)
        {
            throw new InvalidOperationException("Этот заказ уже нельзя отменить.");
        }

        var now = DateTimeOffset.UtcNow;
        var finePolicy = await _settings.GetFinePolicyAsync();
        order.CancelledAtUtc = now;
        order.CancelledByUserId = customerUserId;

        if (order.Status == OrderStatus.AwaitingPayment)
        {
            await RevokePendingOffersAsync(order.Id, now);
            await _payments.VoidOrderPaymentsAsync(order.Id, "Отменено клиентом до оплаты");
            order.FinalPrice = 0m;
            order.CancellationReason = "Отменено клиентом до оплаты";
            order.Status = OrderStatus.Cancelled;
            AddStatusHistory(order, OrderStatus.Cancelled, customerUserId, order.CancellationReason);
            await _db.SaveChangesAsync();
            await NotifyOrderAsync(order);
            return;
        }

        if (order.Status == OrderStatus.Searching)
        {
            await RevokePendingOffersAsync(order.Id, now);
            order.FinalPrice = 0m;
            order.CancellationReason = "Отменено клиентом во время поиска";
            await _payments.VoidOrderPaymentsAsync(order.Id, "Отмена до принятия водителем");
            order.Status = OrderStatus.Cancelled;
            AddStatusHistory(order, OrderStatus.Cancelled, customerUserId, order.CancellationReason);
            await _db.SaveChangesAsync();
            await NotifyOrderAsync(order);
            return;
        }

        if (order.Status is OrderStatus.Accepted or OrderStatus.DriverEnRoute)
        {
            var lateFee = await CalculateLateCancelFeeAsync(order, now);
            if (lateFee > 0m && order.AssignedDriverId is not null)
            {
                await _payments.CaptureOrderPaymentsAsync(
                    order.Id,
                    lateFee,
                    "Платная отмена после принятия водителем");
                await _charges.CreateCustomerChargeFromEscrowAsync(
                    order,
                    ChargeType.CustomerLateCancelFee,
                    lateFee,
                    order.AssignedDriverId,
                    order.DriverSharePercent,
                    now.AddHours(finePolicy.FreezeHours),
                    "Платная отмена после принятия заказа");
                order.FinalPrice = lateFee;
            }
            else
            {
                order.FinalPrice = 0m;
                await _payments.VoidOrderPaymentsAsync(order.Id, "Отмена после принятия водителем");
            }

            order.CancellationReason = lateFee > 0m
                ? "Отменено клиентом после принятия водителем, платная отмена"
                : "Отменено клиентом после принятия водителем без платы";
            order.Status = OrderStatus.Cancelled;
            AddStatusHistory(order, OrderStatus.Cancelled, customerUserId, order.CancellationReason);
            await _db.SaveChangesAsync();
            await NotifyOrderAsync(order);
            return;
        }

        if (order.Status == OrderStatus.Arrived)
        {
            var waitFee = 0m;
            var waitMinutes = 0;
            if (order.WaitStartedAtUtc is not null)
            {
                waitFee = FinancialRules.CalculateWaitFee(
                    order.TotalPrice,
                    order.WaitStartedAtUtc.Value,
                    now,
                    order.WaitFreeMinutes,
                    (int)order.WaitInitialPercent,
                    (int)order.WaitStepPercent,
                    (int)order.WaitMaxPercent);
                waitMinutes = FinancialRules.GetWaitFeeMinutes(
                    order.WaitStartedAtUtc.Value,
                    now,
                    order.WaitFreeMinutes);
            }

            if (waitFee > 0m && order.AssignedDriverId is not null)
            {
                await _payments.CaptureOrderPaymentsAsync(
                    order.Id,
                    waitFee,
                    "Отмена во время ожидания водителя");
                await _charges.CreateCustomerChargeFromEscrowAsync(
                    order,
                    ChargeType.CustomerWaitFee,
                    waitFee,
                    order.AssignedDriverId,
                    100m,
                    now.AddHours(finePolicy.FreezeHours),
                    $"Платное ожидание {waitMinutes} мин.");
                order.WaitFeeAmount = waitFee;
                order.WaitFeeMinutes = waitMinutes;
            }
            else
            {
                await _payments.VoidOrderPaymentsAsync(order.Id, "Отмена во время ожидания водителя");
            }

            order.FinalPrice = waitFee;
            order.CancellationReason = "Отменено клиентом во время ожидания водителя";
            order.Status = OrderStatus.Cancelled;
            AddStatusHistory(order, OrderStatus.Cancelled, customerUserId, order.CancellationReason);
            await _db.SaveChangesAsync();
            await NotifyOrderAsync(order);
            return;
        }

        if (order.Status == OrderStatus.InProgress && order.Trip is not null)
        {
            var tripDistance = await GetTripDistanceAsync(order.Trip);
            var service = FinancialRules.CalculateServiceCharge(
                order.TotalPrice,
                (int)Math.Round(tripDistance, MidpointRounding.AwayFromZero),
                order.EstimatedDistanceMeters);

            order.Trip.CompletedAtUtc = now;
            order.Trip.DistanceMeters = (int)Math.Round(tripDistance, MidpointRounding.AwayFromZero);
            order.FinalDistanceMeters = order.Trip.DistanceMeters;
            order.FinalPrice = service;

            if (order.AssignedDriverId is not null && service > 0m)
            {
                await _payments.CaptureOrderPaymentsAsync(
                    order.Id,
                    service,
                    "Отмена после начала поездки");
                await _charges.CreateServiceChargeAsync(
                    order,
                    service,
                    order.AssignedDriverId.Value,
                    order.DriverSharePercent,
                    "Стоимость фактически выполненной поездки");
            }
            else
            {
                await _payments.VoidOrderPaymentsAsync(order.Id, "Отмена после начала поездки");
            }

            order.CancellationReason = "Отменено клиентом после начала поездки";
            order.Status = OrderStatus.Cancelled;
            AddStatusHistory(order, OrderStatus.Cancelled, customerUserId, order.CancellationReason);
            await _db.SaveChangesAsync();
            await NotifyOrderAsync(order);
        }
    }

    public async Task CancelByDriverAsync(Guid orderId, Guid driverUserId)
    {
        var order = await GetDriverOrderAsync(orderId, driverUserId);
        if (order.Status is OrderStatus.Completed or OrderStatus.Cancelled or OrderStatus.AwaitingPayment or OrderStatus.Searching)
        {
            throw new InvalidOperationException("Этот заказ уже нельзя отменить.");
        }

        var driver = await _db.Drivers.FirstOrDefaultAsync(item => item.UserId == driverUserId)
            ?? throw new InvalidOperationException("Профиль водителя не найден.");
        var finePolicy = await _settings.GetFinePolicyAsync();
        var now = DateTimeOffset.UtcNow;
        var afterStart = order.Status == OrderStatus.InProgress;
        var beforeArrival = order.Status is OrderStatus.Accepted or OrderStatus.DriverEnRoute;
        var fine = afterStart ? finePolicy.Abort : finePolicy.LateCancel;

        var acceptedOffer = await _db.DriverOffers
            .Where(offer => offer.OrderId == order.Id && offer.DriverId == driver.Id && offer.Status == OfferStatus.Accepted)
            .OrderByDescending(offer => offer.OfferedAtUtc)
            .FirstOrDefaultAsync();

        if (fine > 0m)
        {
            await _charges.CreateDriverFineAsync(
                order,
                driver,
                afterStart ? ChargeType.DriverAbortFine : ChargeType.DriverLateCancelFine,
                fine,
                now.AddHours(finePolicy.FreezeHours),
                afterStart
                    ? "Срыв поездки после начала водителем"
                    : beforeArrival
                        ? "Отмена принятого заказа водителем до прибытия"
                        : "Отмена принятого заказа водителем");
        }

        if (acceptedOffer is not null)
        {
            acceptedOffer.Status = OfferStatus.DriverCancelled;
            acceptedOffer.RespondedAtUtc = now;
        }

        var driverName = await _db.Users
            .Where(user => user.Id == driver.UserId)
            .Select(user => user.FullName)
            .FirstOrDefaultAsync() ?? "Водитель";

        if (beforeArrival)
        {
            // The order is not cancelled: it goes back to the search pool.
            // The cancelled offer is moved to the new round so that this driver
            // does not receive the same order again in the new round.
            var newRound = order.OfferRound + 1;
            order.OfferRound = newRound;
            if (acceptedOffer is not null)
            {
                acceptedOffer.OfferRound = newRound;
            }

            order.AssignedDriverId = null;
            order.AssignedCarId = null;
            order.AcceptedAtUtc = null;
            order.AcceptedLatitude = null;
            order.AcceptedLongitude = null;
            order.DriverEnRouteAtUtc = null;
            order.Status = OrderStatus.Searching;
            order.SearchStartedAtUtc = now;
            order.SearchDeadlineAtUtc = now.AddMinutes(order.AutoCancelMinutes);
            order.WaitForDriverUntilUtc = null;
            order.LastOfferResolvedAtUtc = null;
            AddStatusHistory(order, OrderStatus.Searching, driverUserId, "Водитель отменил до прибытия, заказ возвращён в поиск");
            await _db.SaveChangesAsync();
            await NotifyOrderAsync(order, statusEvent: $"{driverName} передумал ехать к Вам", statusEventDurationMs: 2000);
            return;
        }

        if (afterStart && order.Trip is not null)
        {
            var tripDistance = await GetTripDistanceAsync(order.Trip);
            order.Trip.CompletedAtUtc = now;
            order.Trip.DistanceMeters = (int)Math.Round(tripDistance, MidpointRounding.AwayFromZero);
            order.FinalDistanceMeters = order.Trip.DistanceMeters;
        }

        order.FinalPrice = 0m;
        order.CancelledAtUtc = now;
        order.CancelledByUserId = driverUserId;
        order.CancellationReason = afterStart ? "Поездка прервана водителем" : "Отменено водителем после прибытия";
        order.Status = OrderStatus.Cancelled;
        await _payments.VoidOrderPaymentsAsync(order.Id, order.CancellationReason);

        AddStatusHistory(order, OrderStatus.Cancelled, driverUserId, order.CancellationReason);
        await _db.SaveChangesAsync();
        await NotifyOrderAsync(order);
    }

    public async Task CancelNoDriverAsync(Guid orderId, string reason)
    {
        var order = await _db.Orders
            .Include(item => item.Offers)
            .FirstOrDefaultAsync(item => item.Id == orderId)
            ?? throw new InvalidOperationException("Заказ не найден.");

        if (order.Status != OrderStatus.Searching)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        await RevokePendingOffersAsync(order.Id, now);
        order.Status = OrderStatus.Cancelled;
        order.CancelledAtUtc = now;
        order.CancellationReason = reason;
        order.FinalPrice = 0m;
        await _payments.VoidOrderPaymentsAsync(order.Id, reason);

        AddStatusHistory(order, OrderStatus.Cancelled, null, reason);
        await _db.SaveChangesAsync();
        await NotifyOrderAsync(order);
    }

    public async Task CancelCustomerNoShowAsync(Guid orderId, Guid driverUserId)
    {
        var order = await GetDriverOrderAsync(orderId, driverUserId);
        if (order.Status != OrderStatus.Arrived || order.WaitStartedAtUtc is null)
        {
            throw new InvalidOperationException("Клиент может быть отмечен неявившимся только после прибытия.");
        }

        var now = DateTimeOffset.UtcNow;
        var waitFee = FinancialRules.CalculateWaitFee(
            order.TotalPrice,
            order.WaitStartedAtUtc.Value,
            now,
            order.WaitFreeMinutes,
            (int)order.WaitInitialPercent,
            (int)order.WaitStepPercent,
            (int)order.WaitMaxPercent);
        var waitMinutes = FinancialRules.GetWaitFeeMinutes(
            order.WaitStartedAtUtc.Value,
            now,
            order.WaitFreeMinutes);
        var finePolicy = await _settings.GetFinePolicyAsync();

        if (waitFee > 0m && order.AssignedDriverId is not null)
        {
            await _payments.CaptureOrderPaymentsAsync(
                order.Id,
                waitFee,
                "Клиент не вышел к водителю");
            await _charges.CreateCustomerChargeFromEscrowAsync(
                order,
                ChargeType.CustomerWaitFee,
                waitFee,
                order.AssignedDriverId,
                100m,
                now.AddHours(finePolicy.FreezeHours),
                $"Платное ожидание {waitMinutes} мин.");
            order.WaitFeeAmount = waitFee;
            order.WaitFeeMinutes = waitMinutes;
        }
        else
        {
            await _payments.VoidOrderPaymentsAsync(order.Id, "Клиент не вышел к водителю");
        }

        order.FinalPrice = waitFee;
        order.Status = OrderStatus.Cancelled;
        order.CancelledAtUtc = now;
        order.CancellationReason = "Клиент не вышел к водителю";
        AddStatusHistory(order, OrderStatus.Cancelled, null, order.CancellationReason);
        await _db.SaveChangesAsync();
        await NotifyOrderAsync(order);
    }

    public async Task<decimal> GetDriverBalanceAsync(Guid driverUserId)
    {
        var driverId = await _db.Drivers
            .Where(driver => driver.UserId == driverUserId)
            .Select(driver => (Guid?)driver.Id)
            .FirstOrDefaultAsync();
        return driverId is null ? 0m : await _ledger.GetDriverBalanceAsync(driverId.Value);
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

    private async Task RevokePendingOffersAsync(Guid orderId, DateTimeOffset now)
    {
        var offers = await _db.DriverOffers
            .Where(offer => offer.OrderId == orderId && offer.Status == OfferStatus.Pending)
            .ToListAsync();

        foreach (var offer in offers)
        {
            offer.Status = OfferStatus.Revoked;
            offer.RespondedAtUtc = now;
        }
    }

    private async Task SettleCompletedOrderAsync(Order order)
    {
        if (order.AssignedDriverId is null)
        {
            return;
        }

        var driverShare = FinancialRules.RoundMoney(order.TotalPrice * order.DriverSharePercent / 100m);
        var organizationGross = order.TotalPrice - driverShare;
        var acquiringFee = FinancialRules.RoundMoney(order.TotalPrice * order.AcquiringFeePercent / 100m);
        if (acquiringFee > organizationGross)
        {
            acquiringFee = organizationGross;
        }

        var organizationNet = organizationGross - acquiringFee;
        var legs = new List<LedgerLeg>
        {
            new(LedgerAccountCodes.Escrow, order.TotalPrice, 0m, "Escrow клиентских средств", null, order.Id),
            new(
                LedgerAccountCodes.Driver(order.AssignedDriverId.Value),
                0m,
                driverShare,
                "Рабочий баланс водителя",
                order.AssignedDriverId,
                order.Id),
            new(LedgerAccountCodes.OrganizationRevenue, 0m, organizationNet, "Выручка организации", null, order.Id)
        };
        if (acquiringFee > 0m)
        {
            legs.Add(new LedgerLeg(LedgerAccountCodes.PspFee, 0m, acquiringFee, "Комиссия эквайринга", null, order.Id));
        }

        await _ledger.PostAsync(
            "order",
            order.Id,
            $"Завершение заказа {order.Id:N}",
            $"order:{order.Id:N}:completion",
            legs.ToArray());
    }

    private async Task<decimal> CalculateLateCancelFeeAsync(Order order, DateTimeOffset now)
    {
        if (order.AcceptedAtUtc is null ||
            order.AcceptedLatitude is null ||
            order.AcceptedLongitude is null ||
            order.AssignedDriverId is null)
        {
            return 0m;
        }

        var driverId = order.AssignedDriverId.Value;
        var acceptancePoint = new GeoPoint(order.AcceptedLatitude.Value, order.AcceptedLongitude.Value);
        var pickupPoint = new GeoPoint(order.PickupLatitude, order.PickupLongitude);
        var route = await _routing.GetRouteAsync(acceptancePoint, pickupPoint);
        var total = route.DistanceMeters;
        var traveled = await GetTrackDistanceAsync(
            driverId,
            order.AcceptedAtUtc.Value,
            now,
            new GeoPoint(order.AcceptedLatitude.Value, order.AcceptedLongitude.Value));

        return FinancialRules.CalculateLateCancelFee(
            order.TotalPrice,
            (int)Math.Round(traveled, MidpointRounding.AwayFromZero),
            (int)Math.Round(total, MidpointRounding.AwayFromZero),
            order.CancelDistanceThresholdPercent,
            order.CancelFeePercent);
    }

    private async Task<double> GetTripDistanceAsync(Trip trip)
    {
        var positions = await _db.DriverPositions
            .Where(position => position.TripId == trip.Id)
            .OrderBy(position => position.RecordedAtUtc)
            .Select(position => new { position.Latitude, position.Longitude })
            .ToListAsync();

        var points = new List<GeoPoint>
        {
            new(trip.StartLatitude, trip.StartLongitude)
        };
        points.AddRange(positions.Select(position => new GeoPoint(position.Latitude, position.Longitude)));

        return points.Count < 2 ? 0d : _distanceCalculator.CalculateTrack(points);
    }

    private async Task<double> GetTrackDistanceAsync(
        Guid driverId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        GeoPoint? startPoint = null)
    {
        var positions = await _db.DriverPositions
            .Where(position => position.DriverId == driverId &&
                position.RecordedAtUtc >= fromUtc &&
                position.RecordedAtUtc <= toUtc)
            .OrderBy(position => position.RecordedAtUtc)
            .Select(position => new { position.Latitude, position.Longitude })
            .ToListAsync();

        var points = new List<GeoPoint>();
        if (startPoint is not null)
        {
            points.Add(startPoint.Value);
        }

        points.AddRange(positions.Select(position => new GeoPoint(position.Latitude, position.Longitude)));

        return points.Count < 2 ? 0d : _distanceCalculator.CalculateTrack(points);
    }

    private async Task NotifyOrderAsync(
        Order order,
        string? statusEvent = null,
        int? statusEventDurationMs = null)
    {
        var payload = new
        {
            orderId = order.Id,
            status = order.Status.ToString(),
            assignedDriverId = order.AssignedDriverId,
            boostAmount = order.BoostAmount,
            totalPrice = order.TotalPrice,
            statusEvent,
            statusEventDurationMs
        };

        await _hub.Clients.Group(TrackingHub.OrderGroup(order.Id)).SendAsync("OrderChanged", payload);
        await _hub.Clients.Group("staff").SendAsync("OrderChanged", payload);
        if (order.AssignedDriverId is not null)
        {
            await _hub.Clients.Group(TrackingHub.DriverGroup(order.AssignedDriverId.Value)).SendAsync("OrderChanged", payload);
        }
    }

    private static void AddStatusHistory(Order order, OrderStatus status, Guid? userId, string comment)
    {
        order.StatusHistory.Add(new OrderStatusHistory
        {
            OrderId = order.Id,
            Status = status,
            ChangedAtUtc = DateTimeOffset.UtcNow,
            ChangedByUserId = userId,
            Comment = comment
        });
    }
}

public sealed record CreateOrderCommand(
    Guid CustomerUserId,
    string CustomerName,
    string CustomerPhone,
    Guid TariffId,
    double PickupLatitude,
    double PickupLongitude,
    string PickupAddress,
    double DropoffLatitude,
    double DropoffLongitude,
    string DropoffAddress,
    string? Comment,
    decimal BoostAmount);
