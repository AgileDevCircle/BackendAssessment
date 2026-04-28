namespace BackendAssessment.Dtos
{
    public class ReconciliationResultResponse
    {
        // <summary>UTC timestamp when this reconciliation run was executed.</summary>
        public DateTime RunAt { get; set; }

        /// <summary>Total accounts checked.</summary>
        public int AccountsChecked { get; set; }

        /// <summary>Accounts whose computed balance matched the stored balance.</summary>
        public int AccountsMatched { get; set; }

        /// <summary>Accounts with a discrepancy.</summary>
        public int AccountsMismatched { get; set; }

        public IReadOnlyList<AccountReconciliationDetail> Mismatches { get; set; } = [];
    }

    public sealed class AccountReconciliationDetail
    {
        public int AccountId { get; set; }
        public string AccountNumber { get; set; } = string.Empty;
        public string AccountName { get; set; } = string.Empty;

        /// <summary>Balance stored in the BankAccounts row.</summary>
        public decimal StoredBalance { get; set; }

        /// <summary>Balance computed by summing all transactions (credits minus debits).</summary>
        public decimal ComputedBalance { get; set; }

        /// <summary>StoredBalance - ComputedBalance. Non-zero indicates a mismatch.</summary>
        public decimal Discrepancy { get; set; }

        /// <summary>Number of transactions included in the computation.</summary>
        public int TransactionCount { get; set; }
    }
}
