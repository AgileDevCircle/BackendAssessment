namespace BackendAssessment.Models;

public sealed class BankAccount
{
    public int Id { get; set; }
    public string AccountNumber { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public string AccountType { get; set; } = "Savings";
    public string CurrencyCode { get; set; } = "USD";
    public decimal Balance { get; set; }
    /// <summary>Maximum aggregate debit amount allowed per calendar day (UTC). Default 5,000.</summary>
    public decimal DailyTransferLimit { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedUtc { get; set; }

    public ICollection<AccountTransaction> Transactions { get; set; } = [];
}
