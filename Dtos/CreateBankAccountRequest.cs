using System.ComponentModel.DataAnnotations;

namespace BackendAssessment.Dtos;

public sealed class CreateBankAccountRequest
{
    [Required]
    [RegularExpression(@"^\d{6,20}$", ErrorMessage = "AccountNumber must be 6-20 digits.")]
    public string AccountNumber { get; set; } = string.Empty;

    [Required]
    [MaxLength(120)]
    public string AccountName { get; set; } = string.Empty;

    [Required]
    [RegularExpression("^(Savings|Checking|Current|Fixed)$",
        ErrorMessage = "AccountType must be Savings, Checking, Current, or Fixed.")]
    public string AccountType { get; set; } = "Savings";

    [Required]
    [StringLength(3, MinimumLength = 3)]
    public string CurrencyCode { get; set; } = "NGN";

    [Range(0, 1000000000)]
    public decimal OpeningBalance { get; set; }

    [Range(0.01, 10_000_000, ErrorMessage = "DailyTransferLimit must be between 0.01 and 10,000,000.")]
    public decimal DailyTransferLimit { get; set; } = 5_000m;
}
