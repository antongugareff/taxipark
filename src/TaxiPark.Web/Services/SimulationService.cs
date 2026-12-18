using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaxiPark.Core.Abstractions;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Persistence;

namespace TaxiPark.Web.Services;

/// <summary>
/// Server-side movement simulator used by the admin test panel.
/// Positions are written through TrackingService, so the dispatcher map and
/// customer order page receive them exactly like real browser geolocation.
/// </summary>
public sealed class SimulationService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDistanceCalculator _distanceCalculator;
    private readonly ConcurrentDictionary<Guid, SimulationHandle> _simulations = new();

    public SimulationService(
        IServiceScopeFactory scopeFactory,
        IDistanceCalculator distanceCalculator)
    {
        _scopeFactory = scopeFactory;
        _distanceCalculator = distanceCalculator;
    }

    public IReadOnlyCollection<Guid> ActiveDriverIds => _simulations.Keys.ToArray();

    public bool IsRunning(Guid driverId) => _simulations.ContainsKey(driverId);

    public async Task StartAsync(SimulationRequest request)
    {
        var from = new GeoPoint(request.StartLatitude, request.StartLongitude);
        var to = new GeoPoint(request.EndLatitude, request.EndLongitude);

        if (request.SpeedKmh <= 0 || request.SpeedKmh > 150)
        {
            throw new InvalidOperationException("Скорость должна быть от 1 до 150 км/ч.");
        }

        if (request.IntervalSeconds is < 1 or > 30)
        {
            throw new InvalidOperationException("Интервал должен быть от 1 до 30 секунд.");
        }

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var driver = await db.Drivers
            .Include(item => item.Car)
            .FirstOrDefaultAsync(item => item.Id == request.DriverId)
            ?? throw new InvalidOperationException("Водитель не найден.");

        if (!driver.IsActive)
        {
            throw new InvalidOperationException("Водитель отключён.");
        }

        if (!driver.IsOnline)
        {
            throw new InvalidOperationException("Водитель не на линии. Сначала выведите его на линию.");
        }

        if (driver.CarId is null || driver.Car is null)
        {
            throw new InvalidOperationException("У водителя не назначен автомобиль.");
        }

        if (!_simulations.TryAdd(driver.Id, new SimulationHandle()))
        {
            throw new InvalidOperationException("Для этого водителя симуляция уже запущена.");
        }

        var handle = _simulations[driver.Id];
        var distance = _distanceCalculator.Calculate(from, to, DistanceMethod.Haversine);
        var stepMeters = Math.Max(1d, request.SpeedKmh * 1000d / 3600d * request.IntervalSeconds);
        var steps = Math.Clamp((int)Math.Ceiling(distance / stepMeters), 1, 3000);

        handle.DriverUserId = driver.UserId;
        handle.StartLatitude = from.Latitude;
        handle.StartLongitude = from.Longitude;
        handle.EndLatitude = to.Latitude;
        handle.EndLongitude = to.Longitude;
        handle.Steps = steps;
        handle.SpeedKmh = request.SpeedKmh;
        handle.IntervalSeconds = request.IntervalSeconds;
        handle.Cancellation = new CancellationTokenSource();

        _ = Task.Run(() => RunAsync(driver.Id, handle));
    }

    public bool Stop(Guid driverId)
    {
        if (!_simulations.TryGetValue(driverId, out var handle))
        {
            return false;
        }

        handle.Cancellation?.Cancel();
        return true;
    }

    private async Task RunAsync(Guid driverId, SimulationHandle handle)
    {
        try
        {
            var cancellation = handle.Cancellation
                ?? throw new InvalidOperationException("Симуляция не инициализирована.");

            for (var step = 0; step <= handle.Steps; step++)
            {
                cancellation.Token.ThrowIfCancellationRequested();

                var progress = (double)step / handle.Steps;
                var latitude = handle.StartLatitude + (handle.EndLatitude - handle.StartLatitude) * progress;
                var longitude = handle.StartLongitude + (handle.EndLongitude - handle.StartLongitude) * progress;

                using var scope = _scopeFactory.CreateScope();
                var tracking = scope.ServiceProvider.GetRequiredService<TrackingService>();

                try
                {
                    await tracking.AddPositionAsync(
                        handle.DriverUserId,
                        new PositionInput(
                            latitude,
                            longitude,
                            AccuracyMeters: 5f,
                            SpeedKmh: (float)handle.SpeedKmh,
                            RecordedAtUtc: DateTimeOffset.UtcNow),
                        DriverPositionSource.Simulator);
                }
                catch (InvalidOperationException)
                {
                    break;
                }

                if (step < handle.Steps)
                {
                    await Task.Delay(TimeSpan.FromSeconds(handle.IntervalSeconds), cancellation.Token);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Simulation stopped by the admin.
        }
        finally
        {
            _simulations.TryRemove(driverId, out _);
            handle.Cancellation?.Dispose();
        }
    }

    private sealed class SimulationHandle
    {
        public Guid DriverUserId { get; set; }
        public double StartLatitude { get; set; }
        public double StartLongitude { get; set; }
        public double EndLatitude { get; set; }
        public double EndLongitude { get; set; }
        public int Steps { get; set; }
        public double SpeedKmh { get; set; }
        public int IntervalSeconds { get; set; }
        public CancellationTokenSource? Cancellation { get; set; }
    }
}

public sealed record SimulationRequest(
    Guid DriverId,
    double StartLatitude,
    double StartLongitude,
    double EndLatitude,
    double EndLongitude,
    double SpeedKmh,
    int IntervalSeconds);
