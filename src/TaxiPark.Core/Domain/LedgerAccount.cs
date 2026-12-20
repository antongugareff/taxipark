namespace TaxiPark.Core.Domain;

public sealed class LedgerAccount
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public Guid? DriverId { get; set; }

    public Driver? Driver { get; set; }
    public ICollection<LedgerEntry> Entries { get; set; } = new List<LedgerEntry>();
}
