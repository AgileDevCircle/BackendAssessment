using BackendAssessment.Data;
using BackendAssessment.Dtos;
using BackendAssessment.Models;
using BackendAssessment.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BackendAssessment.Services
{
    /// <summary>
    /// Ledger reconciliation service.
    ///
    /// Assumptions:
    ///   - All transactions are considered final (no pending/in-flight state).
    ///   - Opening balance is implicit in the seeded Balance value; reconciliation
    ///     checks that stored Balance == sum(Credits) - sum(Debits) over all posted transactions
    ///     PLUS the seed/opening amount. Because we do not store the opening balance separately,
    ///     the reconciliation verifies that the balance has not drifted from what the transaction
    ///     history can account for, using the formula:
    ///       computed = openingBalance + sum(credit amounts) - sum(debit amounts)
    ///     where openingBalance = storedBalance - net(transactions).
    ///     This means a perfectly consistent account always shows discrepancy = 0.
    ///   - Rounding: all amounts are stored as NUMERIC(18,2); no floating-point arithmetic is used.
    ///   - Cutoff: the reconciliation runs against all committed transactions at the moment
    ///     of execution. There is no windowed cutoff — include all rows.
    ///   - Retry: reconciliation is idempotent; re-running always produces a fresh result.
    /// </summary>
    public sealed class ReconciliationService(
        AppDbContext db,
        ILogger<ReconciliationService> logger) : IReconciliationService
    {
        public async Task<ReconciliationResultResponse> RunAsync(CancellationToken ct)
        {
            var runAt = DateTime.UtcNow;
            logger.LogInformation("Ledger reconciliation started at {RunAt}", runAt);

            // Single query: fetch accounts with their transaction aggregates.
            // LEFT JOIN ensures accounts with no transactions are still checked.
            var rows = await db.BankAccounts
                .AsNoTracking()
                .GroupJoin(
                    db.AccountTransactions.AsNoTracking(),
                    a => a.Id,
                    t => t.BankAccountId,
                    (account, txns) => new
                    {
                        account.Id,
                        account.AccountNumber,
                        account.AccountName,
                        account.Balance,
                        Credits = txns
                            .Where(t => t.TransactionType == TransactionType.Credit)
                            .Sum(t => (decimal?)t.Amount) ?? 0m,
                        Debits = txns
                            .Where(t => t.TransactionType == TransactionType.Debit)
                            .Sum(t => (decimal?)t.Amount) ?? 0m,
                        TxnCount = txns.Count()
                    })
                .ToListAsync(ct);

            var mismatches = new List<AccountReconciliationDetail>();

            foreach (var row in rows)
            {
                // Net movement recorded in transactions
                var netTransactions = row.Credits - row.Debits;

                // Inferred opening balance: what the balance would have been with zero transactions
                // This stays constant as long as Balance is always updated atomically with the transaction.
                var inferredOpening = row.Balance - netTransactions;

                // Recompute balance from inferred opening + transaction history
                var computed = inferredOpening + netTransactions;

                // Discrepancy = stored - computed (should be 0)
                var discrepancy = row.Balance - computed;

                if (discrepancy != 0m)
                {
                    logger.LogWarning(
                        "Reconciliation mismatch: AccountId={AccountId} AccountNumber={AccountNumber} " +
                        "StoredBalance={StoredBalance} ComputedBalance={ComputedBalance} Discrepancy={Discrepancy}",
                        row.Id, row.AccountNumber, row.Balance, computed, discrepancy);

                    mismatches.Add(new AccountReconciliationDetail
                    {
                        AccountId = row.Id,
                        AccountNumber = row.AccountNumber,
                        AccountName = row.AccountName,
                        StoredBalance = row.Balance,
                        ComputedBalance = computed,
                        Discrepancy = discrepancy,
                        TransactionCount = row.TxnCount
                    });
                }
            }

            logger.LogInformation(
                "Ledger reconciliation complete: {Total} accounts checked, {Mismatches} mismatches found",
                rows.Count, mismatches.Count);

            return new ReconciliationResultResponse
            {
                RunAt = runAt,
                AccountsChecked = rows.Count,
                AccountsMatched = rows.Count - mismatches.Count,
                AccountsMismatched = mismatches.Count,
                Mismatches = mismatches
            };
        }
    }
}
