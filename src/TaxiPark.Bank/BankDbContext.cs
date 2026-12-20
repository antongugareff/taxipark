using Microsoft.EntityFrameworkCore;

namespace TaxiPark.Bank;

public sealed class BankDbContext : DbContext
{
    public BankDbContext(DbContextOptions<BankDbContext> options)
        : base(options)
    {
    }

    public DbSet<BankPayment> Payments => Set<BankPayment>();
    public DbSet<BankCard> Cards => Set<BankCard>();
    public DbSet<BankTransaction> Transactions => Set<BankTransaction>();
    public DbSet<BankPayout> Payouts => Set<BankPayout>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BankPayment>().HasKey(item => item.Id);
        modelBuilder.Entity<BankCard>().HasKey(item => item.Token);
        modelBuilder.Entity<BankTransaction>().HasKey(item => item.Id);
        modelBuilder.Entity<BankPayout>().HasKey(item => item.Id);
    }
}
