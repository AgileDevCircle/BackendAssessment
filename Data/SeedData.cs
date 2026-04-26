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

            var admin = new User
            {
                Username = "admin",
                Role = UserRole.Admin,
                IsActive = true
            };
            admin.PasswordHash = hasher.HashPassword(admin, "Admin123!");

            var manager = new User
            {
                Username = "manager",
                Role = UserRole.Manager,
                IsActive = true
            };
            manager.PasswordHash = hasher.HashPassword(manager, "Manager123!");

            var analyst = new User
            {
                Username = "analyst",
                Role = UserRole.User,
                IsActive = true
            };
            analyst.PasswordHash = hasher.HashPassword(analyst, "Analyst123!");

            db.Users.AddRange(admin, manager, analyst);
        }

        if (!db.BankAccounts.Any())
        {
            db.BankAccounts.AddRange(
                new BankAccount
            // Account 1 — Active, high-volume checking
                {
                    AccountNumber = "100000001",
                    AccountName = "Treasury Operating Account",
                    AccountType = "Checking",
                    CurrencyCode = "USD",
                    Balance = 125000.00m,
                    IsActive = true
                },
                new BankAccount
                {
                    AccountNumber = "100000002",
                    AccountName = "Payroll Reserve",
                    AccountType = "Savings",
                    CurrencyCode = "USD",
                    Balance = 54000.00m,
                    IsActive = true
                },
                new BankAccount
                {
                    AccountNumber = "100000003",
                    AccountName = "Dormant Settlement Account",
                    AccountType = "Checking",
                    CurrencyCode = "USD",
                    Balance = 2000.00m,
                    IsActive = false
                }
            );

            db.SaveChanges();

            var accountOne = db.BankAccounts.Single(x => x.AccountNumber == "100000001");
            var accountTwo = db.BankAccounts.Single(x => x.AccountNumber == "100000002");

            db.AccountTransactions.AddRange(
                new AccountTransaction
                {
                    BankAccountId = accountOne.Id,
                    TransactionType = TransactionType.Credit,
                    Amount = 25000.00m,
                    Description = "Quarterly funding",
                    Reference = "FUND-Q1-2026"
                },
                new AccountTransaction
                {
                    BankAccountId = accountOne.Id,
                    TransactionType = TransactionType.Debit,
                    Amount = 5000.00m,
                    Description = "Vendor settlement",
                    Reference = "SETTLE-9281"
                },
                new AccountTransaction
                {
                    BankAccountId = accountTwo.Id,
                    TransactionType = TransactionType.Credit,
                    Amount = 10000.00m,
                    Description = "Monthly payroll reserve",
                    Reference = "PAYROLL-MAR"
                }
            );
        }

        db.SaveChanges();
    }
}
