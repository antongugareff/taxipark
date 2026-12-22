using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Abstractions;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Persistence;

namespace TaxiPark.Web.Services;

public sealed class OrderPreviewService
{
    private readonly AppDbContext _db;
    private readonly IDistanceCalculator _distanceCalculator;
    private readonly IRoadRoutingService _routing;
    private readonly CityService _city;
    private readonly SettingsService _settings;

    public OrderPreviewService(
        AppDbContext db,
        IDistanceCalculator distanceCalculator,
        IRoadRoutingService routing,
        CityService city,
        SettingsService settings)
    {
        _db = db;
        _distanceCalculator = distanceCalculator;
        _routing = routing;
        _city = city;
        _settings = settings;
    }

    public async Task<OrderPreviewResult> PreviewAsync(OrderPreviewRequest request)
    {
        if (!await _city.IsInsideAsync(request.PickupLatitude, request.PickupLongitude) ||
            !await _city.IsInsideAsync(request.DropoffLatitude, request.DropoffLongitude))
        {
            return OrderPreviewResult.OutsideCity();
        }

        var tariffs = await _db.Tariffs
            .Where(tariff => tariff.IsActive)
            .OrderBy(tariff => tariff.BaseFee)
            .ToListAsync();
        if (tariffs.Count == 0)
        {
            return OrderPreviewResult.Failed("Нет активных тарифов.");
        }

        var pickupPoint = new GeoPoint(request.PickupLatitude, request.PickupLongitude);
        var dropoffPoint = new GeoPoint(request.DropoffLatitude, request.DropoffLongitude);
        var route = await _routing.GetRouteAsync(pickupPoint, dropoffPoint);
        var distance = route.DistanceMeters;
        var distanceMeters = (int)Math.Round(distance, MidpointRounding.AwayFromZero);
        if (distanceMeters <= 0)
        {
            return OrderPreviewResult.Failed("Подача и прибытие не могут совпадать.");
        }

        var policy = await _settings.GetOrderPolicyAsync();
        var tariffRows = tariffs
            .Select(tariff => new OrderPreviewTariff(
                tariff.Id,
                tariff.Name,
                FareCalculator.Calculate(tariff.BaseFee, tariff.PerKmRate, distance),
                tariff.BaseFee,
                tariff.PerKmRate))
            .OrderBy(item => item.Price)
            .ToList();

        var selected = request.TariffId is null
            ? tariffRows[0]
            : tariffRows.FirstOrDefault(item => item.Id == request.TariffId.Value) ?? tariffRows[0];

        var boost = FinancialRules.RoundMoney(request.BoostAmount);
        if (boost < 0m || boost % policy.BoostStep != 0m)
        {
            boost = 0m;
        }

        var maxBoost = FinancialRules.CalculateBoostMax(selected.Price, policy.BoostStep, policy.BoostMaxPercent);
        boost = Math.Min(boost, maxBoost);

        return new OrderPreviewResult(
            InsideCity: true,
            DistanceMeters: distanceMeters,
            EtaMinutes: route.DurationSeconds.HasValue
                ? Math.Max(1, (int)Math.Ceiling(route.DurationSeconds.Value / 60d))
                : FinancialRules.CalculateEtaMinutes(distanceMeters, policy.AverageSpeedKmh),
            BasePrice: selected.Price,
            BoostAmount: boost,
            TotalPrice: selected.Price + boost,
            BoostStep: policy.BoostStep,
            BoostMax: maxBoost,
            SelectedTariffId: selected.Id,
            Tariffs: tariffRows,
            Error: null,
            RouteGeometry: route.Points,
            RouteIsFallback: route.IsFallback);
    }
}

public sealed record OrderPreviewRequest(
    double PickupLatitude,
    double PickupLongitude,
    double DropoffLatitude,
    double DropoffLongitude,
    Guid? TariffId,
    decimal BoostAmount);

public sealed record OrderPreviewTariff(
    Guid Id,
    string Name,
    decimal Price,
    decimal BaseFee,
    decimal PerKmRate);

public sealed record OrderPreviewResult(
    bool InsideCity,
    int DistanceMeters,
    int EtaMinutes,
    decimal BasePrice,
    decimal BoostAmount,
    decimal TotalPrice,
    int BoostStep,
    decimal BoostMax,
    Guid? SelectedTariffId,
    IReadOnlyList<OrderPreviewTariff> Tariffs,
    string? Error,
    IReadOnlyList<GeoPoint> RouteGeometry,
    bool RouteIsFallback)
{
    public static OrderPreviewResult OutsideCity()
        => new(false, 0, 0, 0m, 0m, 0m, 0, 0m, null, Array.Empty<OrderPreviewTariff>(), "Точка вне зоны обслуживания Вольска.", Array.Empty<GeoPoint>(), false);

    public static OrderPreviewResult Failed(string error)
        => new(false, 0, 0, 0m, 0m, 0m, 0, 0m, null, Array.Empty<OrderPreviewTariff>(), error, Array.Empty<GeoPoint>(), false);
}
