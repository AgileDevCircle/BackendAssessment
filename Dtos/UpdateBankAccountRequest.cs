using System.ComponentModel.DataAnnotations;

namespace BackendAssessment.Dtos;

public sealed class UpdateBankAccountRequest
{
    [Required]
    [MaxLength(120)]
    public string AccountName { get; set; } = string.Empty;

    [Required]
    [MaxLength(20)]
    public string AccountType { get; set; } = "Checking";

    [Required]
    [StringLength(3, MinimumLength = 3)]
    public string CurrencyCode { get; set; } = "USD";

    public bool IsActive { get; set; }
}
