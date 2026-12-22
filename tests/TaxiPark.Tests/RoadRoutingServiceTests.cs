using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using TaxiPark.Core.Domain;
using TaxiPark.Distance;
using TaxiPark.Web.Services;

namespace TaxiPark.Tests;

public sealed class RoadRoutingServiceTests
{
    [Fact]
    public async Task Route_uses_osrm_distance_duration_and_geometry()
    {
        var handler = new StubHandler(request => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""
                {"code":"Ok","routes":[{"distance":2245.4,"duration":193.8,"geometry":{"coordinates":[[47.3794,52.0456],[47.38,52.046],[47.3615,52.0573]]}}]}
                """, Encoding.UTF8, "application/json")
        });
        var service = CreateService(handler);

        var result = await service.GetRouteAsync(new GeoPoint(52.0456, 47.3794), new GeoPoint(52.0573, 47.3615));

        Assert.False(result.IsFallback);
        Assert.Equal(2245.4, result.DistanceMeters, precision: 1);
        Assert.Equal(193.8, result.DurationSeconds!.Value, precision: 1);
        Assert.Equal(3, result.Points.Count);
        Assert.Equal(52.0456, result.Points[0].Latitude, precision: 4);
    }

    [Fact]
    public async Task Route_falls_back_to_haversine_when_osrm_fails()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException("OSRM unavailable"));
        var service = CreateService(handler);
        var from = new GeoPoint(52.0456, 47.3794);
        var to = new GeoPoint(52.0573, 47.3615);

        var result = await service.GetRouteAsync(from, to);

        Assert.True(result.IsFallback);
        Assert.Equal(new DistanceCalculator().Calculate(from, to, DistanceMethod.Haversine), result.DistanceMeters, precision: 1);
        Assert.Null(result.DurationSeconds);
        Assert.Equal(2, result.Points.Count);
    }

    [Fact]
    public async Task Table_returns_road_distances_and_falls_back_per_destination()
    {
        var handler = new StubHandler(request => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""
                {"code":"Ok","distances":[[0,1200,0]],"durations":[[0,100,10]]}
                """, Encoding.UTF8, "application/json")
        });
        var service = CreateService(handler);
        var origin = new GeoPoint(52.0456, 47.3794);
        var destinations = new[] { new GeoPoint(52.05, 47.38), new GeoPoint(52.06, 47.36) };

        var result = await service.GetTableAsync(origin, destinations);

        Assert.Equal(2, result.Count);
        Assert.Equal(1200, result[0].DistanceMeters);
        Assert.False(result[0].IsFallback);
        Assert.Equal(0, result[1].DistanceMeters);
    }

    private static OsrmRoadRoutingService CreateService(HttpMessageHandler handler)
        => new(
            new HttpClient(handler) { BaseAddress = new Uri("https://osrm.test/") },
            new DistanceCalculator(),
            new MemoryCache(new MemoryCacheOptions()),
            NullLogger<OsrmRoadRoutingService>.Instance);

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(_handler(request));
    }
}
