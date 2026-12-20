namespace TaxiPark.Core.Domain;

public sealed class LedgerEntry
{
    public long Id { get; set; }
    public Guid TransactionId { get; set; }
    public Guid AccountId { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public Guid? OrderId { get; set; }

    public LedgerTransaction Transaction { get; set; } = null!;
    public LedgerAccount Account { get; set; } = null!;
}
