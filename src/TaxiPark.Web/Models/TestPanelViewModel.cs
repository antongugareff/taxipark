using TaxiPark.Core.Domain;
using TaxiPark.Web.Services;

namespace TaxiPark.Web.Models;

public sealed class TestPanelViewModel
{
    public IReadOnlyList<DriverOption> Drivers { get; set; } = Array.Empty<DriverOption>();
    public IReadOnlyList<DriverOnMapInfo> OnlinePositions { get; set; } = Array.Empty<DriverOnMapInfo>();
    public IReadOnlyList<Guid> ActiveSimulationDriverIds { get; set; } = Array.Empty<Guid>();
    public DistanceCalculatorInput Calculator { get; set; } = new();
    public SimulationStartViewModel Simulation { get; set; } = new();
    public IReadOnlyDictionary<DistanceMethod, double>? DistanceResults { get; set; }
}
