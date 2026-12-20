namespace TaxiPark.Core.Domain;

public sealed class Ticket
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public TicketType Type { get; set; }
    public TicketStatus Status { get; set; } = TicketStatus.Open;
    public Guid CreatedByUserId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? ChargeId { get; set; }
    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public Guid? ResolvedByUserId { get; set; }
    public string? Resolution { get; set; }
    public string? ResolutionNote { get; set; }

    public Order? Order { get; set; }
    public Charge? Charge { get; set; }
    public ICollection<TicketMessage> Messages { get; set; } = new List<TicketMessage>();
}
