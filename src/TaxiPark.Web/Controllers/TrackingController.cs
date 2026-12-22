using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TaxiPark.Core.Abstractions;
using TaxiPark.Core.Domain;
using TaxiPark.Core.Security;
using TaxiPark.Infrastructure.Identity;
using TaxiPark.Web.Models;
using TaxiPark.Web.Services;

namespace TaxiPark.Web.Controllers;

[ApiController]
[Authorize]
[Route("api/tracking")]
public sealed class TrackingController : ControllerBase
{
    private readonly TrackingService _tracking;
    private readonly OrderService _orders;
    private readonly IRoadRoutingService _routing;
    private readonly UserManager<ApplicationUser> _users;

    public TrackingController(
        TrackingService tracking,
        OrderService orders,
        IRoadRoutingService routing,
        UserManager<ApplicationUser> users)
    {
        _tracking = tracking;
        _orders = orders;
        _routing = routing;
        _users = users;
    }

    [HttpPost("positions")]
    [Authorize(Roles = RoleNames.Driver)]
    public async Task<IActionResult> AddPosition([FromBody] PositionRequest request)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        try
        {
            await _tracking.AddPositionAsync(
                user.Id,
                new PositionInput(
                    request.Latitude,
                    request.Longitude,
                    request.AccuracyMeters,
                    request.SpeedKmh,
                    request.HeadingDegrees,
                    request.RecordedAtUtc),
                DriverPositionSource.Browser);

            return NoContent();
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpPost("orders/{orderId:guid}/route-to-pickup")]
    [Authorize(Roles = RoleNames.Driver)]
    public async Task<IActionResult> RouteToPickup(Guid orderId, [FromBody] DriverRouteRequest request)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var order = await _orders.GetOrderAsync(orderId);
        if (order is null || order.AssignedDriver?.UserId != user.Id)
        {
            return NotFound();
        }

        if (order.Status != OrderStatus.DriverEnRoute)
        {
            return BadRequest(new { error = "Маршрут к подаче нужен только в статусе «В пути к клиенту»." });
        }

        try
        {
            var route = await _routing.GetRouteAsync(
                new GeoPoint(request.Latitude, request.Longitude),
                new GeoPoint(order.PickupLatitude, order.PickupLongitude));
            return Ok(new
            {
                distanceMeters = route.DistanceMeters,
                durationSeconds = route.DurationSeconds,
                points = route.Points,
                isFallback = route.IsFallback
            });
        }
        catch (ArgumentOutOfRangeException)
        {
            return BadRequest(new { error = "Некорректные координаты." });
        }
    }

    [HttpGet("drivers")]
    [Authorize(Roles = $"{RoleNames.Support},{RoleNames.Admin}")]
    public async Task<IActionResult> GetDrivers()
    {
        var positions = await _tracking.GetLatestPositionsAsync();
        return Ok(positions);
    }

    [HttpGet("orders/{orderId:guid}/driver")]
    [Authorize(Roles = $"{RoleNames.Customer},{RoleNames.Support},{RoleNames.Admin}")]
    public async Task<IActionResult> GetOrderDriverPosition(Guid orderId)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var order = await _orders.GetOrderAsync(orderId);
        if (order is null)
        {
            return NotFound();
        }

        var isStaff = User.IsInRole(RoleNames.Support) || User.IsInRole(RoleNames.Admin);
        if (!isStaff && order.CustomerUserId != user.Id)
        {
            return Forbid();
        }

        var position = await _tracking.GetOrderDriverPositionAsync(orderId);
        return position is null ? NotFound() : Ok(position);
    }
}


public sealed record DriverRouteRequest(double Latitude, double Longitude);
