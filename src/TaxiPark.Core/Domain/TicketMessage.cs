namespace TaxiPark.Core.Domain;

public sealed class TicketMessage
{
    public long Id { get; set; }
    public Guid TicketId { get; set; }
    public Guid AuthorUserId { get; set; }
    public bool IsStaff { get; set; }
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public Ticket Ticket { get; set; } = null!;
}
