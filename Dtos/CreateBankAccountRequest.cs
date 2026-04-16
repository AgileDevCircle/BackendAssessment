using System.ComponentModel.DataAnnotations;

namespace BackendAssessment.Dtos;

public sealed class CreateBankAccountRequest
{
    [Required]
    [MaxLength(20)]
    public string AccountNumber { get; set; } = string.Empty;

    [Required]
    [MaxLength(120)]
    public string AccountName { get; set; } = string.Empty;

    [Required]
    [MaxLength(20)]
    public string AccountType { get; set; } = "Savings";

    [Required]
    [StringLength(3, MinimumLength = 3)]
    public string CurrencyCode { get; set; } = "NGN";

    [Range(0, 1000000000)]
    public decimal OpeningBalance { get; set; }
}
