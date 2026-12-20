using TaxiPark.Core.Domain;

namespace TaxiPark.Web.Models;

public sealed class DriverDashboardViewModel
{
    public Driver? Driver { get; set; }
    public Order? Order { get; set; }
    public DriverOffer? PendingOffer { get; set; }
    public decimal Balance { get; set; }
    public IReadOnlyList<PayoutRequest> Payouts { get; set; } = Array.Empty<PayoutRequest>();
    public IReadOnlyList<Charge> Charges { get; set; } = Array.Empty<Charge>();
    public IReadOnlyList<Ticket> Tickets { get; set; } = Array.Empty<Ticket>();
}
