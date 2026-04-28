using BackendAssessment.Dtos;

namespace BackendAssessment.Services.Interfaces
{
    public interface IReconciliationService
    {
        /// <summary>
        /// Runs a full ledger reconciliation across all accounts.
        /// Compares the stored Balance against the sum of posted transactions.
        /// </summary>
        Task<ReconciliationResultResponse> RunAsync(CancellationToken ct);
    }
}
