using Microsoft.EntityFrameworkCore;

namespace TaxiPark.Bank;

public sealed class BankDbContext : DbContext
{
    public BankDbContext(DbContextOptions<BankDbContext> options)
        : base(options)
    {
    }

    public DbSet<BankUser> BankUsers => Set<BankUser>();
    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();
    public DbSet<BankCard> Cards => Set<BankCard>();
    public DbSet<BankPayment> Payments => Set<BankPayment>();
    public DbSet<BankTransaction> Transactions => Set<BankTransaction>();
    public DbSet<BankPayout> Payouts => Set<BankPayout>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BankUser>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Email).HasMaxLength(200).IsRequired();
            entity.Property(item => item.FullName).HasMaxLength(200).IsRequired();
            entity.Property(item => item.PasswordHash).IsRequired();
            entity.HasIndex(item => item.Email).IsUnique();
        });

        modelBuilder.Entity<BankAccount>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Number).HasMaxLength(40).IsRequired();
            entity.HasIndex(item => item.Number).IsUnique();
            entity.HasOne(item => item.BankUser)
                .WithOne(user => user.Account)
                .HasForeignKey<BankAccount>(item => item.BankUserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BankCard>(entity =>
        {
            entity.HasKey(item => item.Token);
            entity.Property(item => item.CardNumberHash).HasMaxLength(80).IsRequired();
            entity.Property(item => item.Mask).HasMaxLength(40).IsRequired();
            entity.Property(item => item.Last4).HasMaxLength(4).IsRequired();
            entity.Property(item => item.HolderName).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Expiry).HasMaxLength(10).IsRequired();
            entity.HasIndex(item => item.CardNumberHash).IsUnique();
            entity.HasOne(item => item.Account)
                .WithMany(account => account.Cards)
                .HasForeignKey(item => item.AccountId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BankPayment>().HasKey(item => item.Id);

        modelBuilder.Entity<BankTransaction>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Type).HasMaxLength(40).IsRequired();
            entity.Property(item => item.Direction).HasMaxLength(10).IsRequired();
            entity.Property(item => item.Description).HasMaxLength(500);
            entity.Property(item => item.Reference).HasMaxLength(200);
            entity.HasOne(item => item.Account)
                .WithMany(account => account.Transactions)
                .HasForeignKey(item => item.AccountId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BankPayout>().HasKey(item => item.Id);
    }
}
