namespace BackendAssessment.Dtos;

public sealed class TransactionResponse
{
    public int Id { get; set; }
    public int BankAccountId { get; set; }
    public string TransactionType { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Description { get; set; } = string.Empty;
    public string Reference { get; set; } = string.Empty;
    public string? CreatedBy { get; set; }
    public DateTime CreatedUtc { get; set; }
}
