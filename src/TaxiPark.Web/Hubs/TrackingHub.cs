using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Security;
using TaxiPark.Infrastructure.Persistence;

namespace TaxiPark.Web.Hubs;

[Authorize]
public sealed class TrackingHub : Hub
{
    private readonly AppDbContext _db;

    public TrackingHub(AppDbContext db)
    {
        _db = db;
    }

    public override async Task OnConnectedAsync()
    {
        if (Context.User?.IsInRole(RoleNames.Admin) == true || Context.User?.IsInRole(RoleNames.Support) == true)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, "staff");
        }

        if (Context.User?.IsInRole(RoleNames.Driver) == true)
        {
            var userIdValue = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (Guid.TryParse(userIdValue, out var userId))
            {
                var driverId = await _db.Drivers
                    .Where(driver => driver.UserId == userId)
                    .Select(driver => (Guid?)driver.Id)
                    .FirstOrDefaultAsync();
                if (driverId is not null)
                {
                    await Groups.AddToGroupAsync(Context.ConnectionId, DriverGroup(driverId.Value));
                }
            }
        }

        await base.OnConnectedAsync();
    }

    public async Task SubscribeToOrder(Guid orderId)
    {
        var userIdValue = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdValue, out var userId))
        {
            return;
        }

        var order = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(item => item.Id == orderId);
        if (order is null)
        {
            return;
        }

        var isStaff = Context.User?.IsInRole(RoleNames.Admin) == true ||
            Context.User?.IsInRole(RoleNames.Support) == true;
        if (!isStaff && order.CustomerUserId != userId)
        {
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, OrderGroup(orderId));
    }

    public async Task UnsubscribeFromOrder(Guid orderId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, OrderGroup(orderId));
    }

    public static string OrderGroup(Guid orderId) => $"order-{orderId}";

    public static string DriverGroup(Guid driverId) => $"driver-{driverId}";
}
