namespace BackendAssessment.Dtos;

public sealed class BankAccountResponse
{
    public int Id { get; set; }
    public string AccountNumber { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public string AccountType { get; set; } = string.Empty;
    public string CurrencyCode { get; set; } = string.Empty;
    public decimal Balance { get; set; }
    public decimal DailyTransferLimit { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedUtc { get; set; }
}
