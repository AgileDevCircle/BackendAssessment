using System.ComponentModel.DataAnnotations;

namespace BackendAssessment.Dtos;

public sealed class UpdateBankAccountRequest
{
    [Required]
    [MaxLength(120)]
    [MinLength(2)]
    public string AccountName { get; set; } = string.Empty;

    [Required]
    [MaxLength(20)]
    // Strengthened: allowlist per Task 2 — only known account types accepted.
    [RegularExpression("^(Savings|Checking|Current|Fixed)$",
      ErrorMessage = "AccountType must be Savings, Checking, Current, or Fixed.")]
    public string AccountType { get; set; } = "Checking";

    [Required]
    [StringLength(3, MinimumLength = 3)]
    public string CurrencyCode { get; set; } = "USD";

    public bool IsActive { get; set; }

    [Range(0.01, 10_000_000, ErrorMessage = "DailyTransferLimit must be between 0.01 and 10,000,000.")]
    public decimal DailyTransferLimit { get; set; } = 5_000m;
}
