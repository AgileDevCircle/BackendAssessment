using BackendAssessment.Models;
using Microsoft.AspNetCore.Identity;

namespace BackendAssessment.Data;

public static class SeedData
{
    public static void Initialize(AppDbContext db)
    {
        if (!db.Users.Any())
        {
            var hasher = new PasswordHasher<User>();

            var admin = new User { Username = "admin", Role = UserRole.Admin, IsActive = true };
            admin.PasswordHash = hasher.HashPassword(admin, "Admin123!");

            var manager = new User { Username = "manager", Role = UserRole.Manager, IsActive = true };
            manager.PasswordHash = hasher.HashPassword(manager, "Manager123!");

            var analyst = new User { Username = "analyst", Role = UserRole.User, IsActive = true };
            analyst.PasswordHash = hasher.HashPassword(analyst, "Analyst123!");

            db.Users.AddRange(admin, manager, analyst);
            db.SaveChanges();
        }

        if (!db.BankAccounts.Any())
        {
            var utcBase = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);

            var treasury = new BankAccount
            {
                AccountNumber = "100000001",
                AccountName = "Treasury Operating Account",
                AccountType = "Checking",
                CurrencyCode = "USD",
                Balance = 125_000.00m,
                DailyTransferLimit = 50_000m,
                IsActive = true,
                CreatedUtc = utcBase
            };

            var payroll = new BankAccount
            {
                AccountNumber = "100000002",
                AccountName = "Payroll Reserve",
                AccountType = "Savings",
                CurrencyCode = "USD",
                Balance = 54_000.00m,
                DailyTransferLimit = 20_000m,
                IsActive = true,
                CreatedUtc = utcBase.AddDays(1)
            };

            var dormant = new BankAccount
            {
                AccountNumber = "100000003",
                AccountName = "Dormant Settlement Account",
                AccountType = "Checking",
                CurrencyCode = "USD",
                Balance = 2_000.00m,
                DailyTransferLimit = 5_000m,
                IsActive = false,
                CreatedUtc = utcBase.AddDays(-180)
            };

            var eurFx = new BankAccount
            {
                AccountNumber = "100000004",
                AccountName = "EUR FX Reserve",
                AccountType = "Current",
                CurrencyCode = "EUR",
                Balance = 80_000.00m,
                DailyTransferLimit = 30_000m,
                IsActive = true,
                CreatedUtc = utcBase.AddDays(5)
            };

            var clientEscrow = new BankAccount
            {
                AccountNumber = "100000005",
                AccountName = "Client Escrow Reserve",
                AccountType = "Savings",
                CurrencyCode = "USD",
                Balance = 500.00m,
                DailyTransferLimit = 1_000m,
                IsActive = true,
                CreatedUtc = utcBase.AddDays(10)
            };

            db.BankAccounts.AddRange(treasury, payroll, dormant, eurFx, clientEscrow);
            db.SaveChanges();

            var t1 = utcBase.AddHours(1);
            db.AccountTransactions.AddRange(
                Txn(treasury.Id, TransactionType.Credit, 25_000.00m, "Quarterly funding Q1", "FUND-Q1-2026", "admin", t1),
                Txn(treasury.Id, TransactionType.Debit, 5_000.00m, "Vendor settlement", "SETTLE-9281", "manager", t1.AddHours(2)),
                Txn(treasury.Id, TransactionType.Credit, 5_000.00m, "Reversal SETTLE-9281", "REV-9281", "admin", t1.AddHours(3)),
                Txn(treasury.Id, TransactionType.Debit, 10_000.00m, "Payroll transfer Mar", "PAY-MAR-2026", "manager", t1.AddDays(5)),
                Txn(treasury.Id, TransactionType.Credit, 10_000.00m, "Inter-bank receipt", "IBR-00041", "admin", t1.AddDays(10))
            );

            var t2 = utcBase.AddHours(2);
            db.AccountTransactions.AddRange(
                Txn(payroll.Id, TransactionType.Credit, 10_000.00m, "Monthly payroll reserve", "PAYROLL-MAR", "manager", t2),
                Txn(payroll.Id, TransactionType.Debit, 2_000.00m, "Staff advance", "ADV-00012", "manager", t2.AddDays(3)),
                Txn(payroll.Id, TransactionType.Credit, 2_000.00m, "Advance repayment", "REP-00012", "manager", t2.AddDays(15))
            );

            var t4 = utcBase.AddHours(4);
            db.AccountTransactions.AddRange(
                Txn(eurFx.Id, TransactionType.Credit, 20_000.00m, "FX funding tranche", "FX-TRANCHE-01", "admin", t4),
                Txn(eurFx.Id, TransactionType.Debit, 5_000.00m, "FX hedging cost", "FX-HEDGE-01", "admin", t4.AddDays(7)),
                Txn(eurFx.Id, TransactionType.Credit, 5_000.00m, "FX hedge settlement", "FX-SETTLE-01", "admin", t4.AddDays(14))
            );

            // Escrow: opening 500 — no transactions
            db.SaveChanges();
        }
    }

    private static AccountTransaction Txn(
        int accountId, string type, decimal amount,
        string description, string reference, string createdBy, DateTime createdUtc) =>
        new()
        {
            BankAccountId = accountId,
            TransactionType = type,
            Amount = amount,
            Description = description,
            Reference = reference,
            CreatedBy = createdBy,
            CreatedUtc = createdUtc
        };
}