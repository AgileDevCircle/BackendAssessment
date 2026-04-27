using BackendAssessment.Models;
using Microsoft.EntityFrameworkCore;

namespace BackendAssessment.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();
    public DbSet<AccountTransaction> AccountTransactions => Set<AccountTransaction>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(x => x.Username).IsUnique();
            entity.Property(x => x.Username).HasMaxLength(100).IsRequired();
            entity.Property(x => x.PasswordHash).HasMaxLength(500).IsRequired();
            entity.Property(x => x.Role).HasMaxLength(50).IsRequired();
        });

        modelBuilder.Entity<BankAccount>(entity =>
        {
            entity.Property(x => x.AccountNumber).HasMaxLength(20).IsRequired();
            entity.Property(x => x.AccountName).HasMaxLength(120).IsRequired();
            entity.Property(x => x.AccountType).HasMaxLength(20).IsRequired();
            entity.Property(x => x.CurrencyCode).HasMaxLength(3).IsRequired();
            entity.Property(x => x.Balance).HasPrecision(18, 2);
            entity.Property(x => x.DailyTransferLimit).IsRequired().HasPrecision(18, 2).HasDefaultValue(5_000m);

            entity.HasIndex(x => x.AccountNumber).IsUnique();
            entity.HasIndex(x => new { x.IsActive, x.CreatedUtc });
        });

        modelBuilder.Entity<AccountTransaction>(entity =>
        {
            entity.Property(x => x.TransactionType).HasMaxLength(10).IsRequired();
            entity.Property(x => x.Amount).HasPrecision(18, 2);
            entity.Property(x => x.Description).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Reference).HasMaxLength(50).IsRequired();

            entity.HasIndex(x => new { x.BankAccountId, x.CreatedUtc });
            entity.HasOne(x => x.BankAccount)
                .WithMany(x => x.Transactions)
                .HasForeignKey(x => x.BankAccountId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<IdempotencyRecord>(entity =>
        {
            entity.Property(x => x.IdempotencyKey).HasMaxLength(128).IsRequired();
            entity.Property(x => x.RequestHash).HasMaxLength(64).IsRequired();
            entity.Property(x => x.ResponseBody).IsRequired();

            entity.HasIndex(x => x.IdempotencyKey).IsUnique();
            entity.HasIndex(x => x.ExpiresUtc);
        });
    }
}
