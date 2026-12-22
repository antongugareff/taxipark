using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Persistence;

namespace TaxiPark.Web.Services;

public sealed class DriverRatingService
{
    private readonly AppDbContext _db;

    public DriverRatingService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<decimal?> GetAverageRatingAsync(Guid driverId)
    {
        var ratings = await _db.Orders
            .Where(order => order.AssignedDriverId == driverId &&
                order.Status == OrderStatus.Completed &&
                order.CustomerRating != null)
            .OrderByDescending(order => order.CompletedAtUtc)
            .Select(order => order.CustomerRating!.Value)
            .Take(100)
            .ToListAsync();

        if (ratings.Count == 0)
        {
            return null;
        }

        return (decimal)Math.Round(ratings.Average(), 1, MidpointRounding.AwayFromZero);
    }

    public async Task<DriverStatistics> GetStatisticsAsync(Guid driverId)
    {
        var driverUserId = await _db.Drivers
            .Where(driver => driver.Id == driverId)
            .Select(driver => (Guid?)driver.UserId)
            .FirstOrDefaultAsync();

        var completed = await _db.Orders.CountAsync(order =>
            order.AssignedDriverId == driverId && order.Status == OrderStatus.Completed);
        var ratings = await _db.Orders.CountAsync(order =>
            order.AssignedDriverId == driverId &&
            order.Status == OrderStatus.Completed &&
            order.CustomerRating != null);
        var cancelled = driverUserId is null
            ? 0
            : await _db.Orders.CountAsync(order =>
                order.AssignedDriverId == driverId &&
                order.Status == OrderStatus.Cancelled &&
                order.CancelledByUserId == driverUserId);
        var average = await GetAverageRatingAsync(driverId);

        return new DriverStatistics(completed, cancelled, ratings, average);
    }
}

public sealed record DriverStatistics(
    int CompletedOrdersCount,
    int DriverCancelledOrdersCount,
    int RatingsCount,
    decimal? AverageRating);
