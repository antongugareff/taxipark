using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Persistence;
using TaxiPark.Web.Models;

namespace TaxiPark.Web.Services;

public sealed class CustomerOrderPresentationService
{
    private readonly AppDbContext _db;
    private readonly DriverRatingService _ratings;

    public CustomerOrderPresentationService(AppDbContext db, DriverRatingService ratings)
    {
        _db = db;
        _ratings = ratings;
    }

    public async Task<CustomerOrderCardViewModel> BuildAsync(Order order)
    {
        var driver = order.AssignedDriver;
        var driverName = driver is null
            ? null
            : await _db.Users
                .Where(user => user.Id == driver.UserId)
                .Select(user => user.FullName)
                .FirstOrDefaultAsync();
        var driverPhone = driver is null
            ? null
            : await _db.Users
                .Where(user => user.Id == driver.UserId)
                .Select(user => user.PhoneNumber)
                .FirstOrDefaultAsync();
        var rating = driver is null ? null : await _ratings.GetAverageRatingAsync(driver.Id);

        return Build(order, driverName, driverPhone, rating);
    }

    public async Task<List<CustomerOrderCardViewModel>> BuildManyAsync(IReadOnlyCollection<Order> orders)
    {
        var driverIds = orders
            .Where(order => order.AssignedDriver is not null)
            .Select(order => order.AssignedDriver!.Id)
            .Distinct()
            .ToList();
        var driverUserIds = orders
            .Where(order => order.AssignedDriver is not null)
            .Select(order => order.AssignedDriver!.UserId)
            .Distinct()
            .ToList();

        var names = await _db.Users
            .Where(user => driverUserIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.FullName);
        var phones = await _db.Users
            .Where(user => driverUserIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.PhoneNumber);
        var ratings = new Dictionary<Guid, decimal?>();
        foreach (var driverId in driverIds)
        {
            ratings[driverId] = await _ratings.GetAverageRatingAsync(driverId);
        }

        return orders
            .Select(order =>
            {
                var driver = order.AssignedDriver;
                return Build(
                    order,
                    driver is null ? null : names.GetValueOrDefault(driver.UserId),
                    driver is null ? null : phones.GetValueOrDefault(driver.UserId),
                    driver is null ? null : ratings.GetValueOrDefault(driver.Id));
            })
            .ToList();
    }

    public static bool IsRepeatable(Order order) =>
        order.Status == OrderStatus.Cancelled &&
        order.CancelledByUserId is not null &&
        order.CancelledByUserId == order.CustomerUserId &&
        string.Equals(order.CancellationReason, "Отменено клиентом во время поиска", StringComparison.Ordinal);

    private static CustomerOrderCardViewModel Build(
        Order order,
        string? driverName,
        string? driverPhone,
        decimal? driverRating)
    {
        var driver = order.AssignedDriver;
        var car = order.AssignedCar ?? driver?.Car;
        var name = driverName ?? "Водитель";
        var pendingOffer = order.Offers.Any(offer => offer.Status == OfferStatus.Pending);
        var statusText = order.Status switch
        {
            OrderStatus.AwaitingPayment => "Ожидает оплаты",
            OrderStatus.Searching when pendingOffer => "Предлагаем заказ водителю",
            OrderStatus.Searching => "Ожидаем водителя",
            OrderStatus.Accepted or OrderStatus.DriverEnRoute => $"{name} едет к Вам",
            OrderStatus.Arrived => $"{name} ждёт Вас",
            OrderStatus.InProgress => "В процессе выполнения",
            OrderStatus.Completed => "Поездка завершена",
            OrderStatus.Cancelled => "Заказ отменён",
            _ => order.Status.ToString()
        };

        var now = DateTimeOffset.UtcNow;
        var canRate = order.Status == OrderStatus.Completed &&
            order.CustomerRating is null &&
            order.CompletedAtUtc is not null &&
            now <= order.CompletedAtUtc.Value.AddHours(12);

        return new CustomerOrderCardViewModel
        {
            Order = order,
            DriverName = driver is null ? null : driverName,
            DriverPhone = driver is null ? null : driverPhone,
            DriverCarModel = car?.Model,
            DriverPlate = car?.PlateNumber,
            DriverRating = driverRating,
            StatusText = statusText,
            HasPendingOffer = pendingOffer,
            CanPay = order.Status == OrderStatus.AwaitingPayment,
            CanCancel = OrderStatusRules.CustomerActive.Contains(order.Status),
            CanBoost = order.Status == OrderStatus.Searching &&
                !pendingOffer &&
                order.WaitForDriverUntilUtc is not null &&
                now >= order.WaitForDriverUntilUtc.Value,
            WaitForDriverUntilUtc = order.WaitForDriverUntilUtc,
            SearchDeadlineAtUtc = order.SearchDeadlineAtUtc,
            CanRate = canRate,
            IsRated = order.CustomerRating is not null,
            IsCompleted = order.Status == OrderStatus.Completed,
            IsCancelled = order.Status == OrderStatus.Cancelled,
            CanRepeat = IsRepeatable(order)
        };
    }
}
