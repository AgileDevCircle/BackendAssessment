namespace BackendAssessment.Models;

public sealed class AccountTransaction
{
    public int Id { get; set; }
    public int BankAccountId { get; set; }
    public string TransactionType { get; set; } = global::BackendAssessment.Models.TransactionType.Credit;
    public decimal Amount { get; set; }
    public string Description { get; set; } = string.Empty;
    public string Reference { get; set; } = string.Empty;
    /// <summary>Username of the user who posted the transaction (audit trail).</summary>
    public string? CreatedBy { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    public BankAccount? BankAccount { get; set; }
}
