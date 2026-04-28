using System.ComponentModel.DataAnnotations;

namespace BackendAssessment.Dtos;

public sealed class CreateTransactionRequest
{
    [Required]
    [MaxLength(10)]
    [RegularExpression("^(?i)(credit|debit)$", 
        ErrorMessage = "TransactionType must be Credit or Debit.")]
    public string TransactionType { get; set; } = "Credit";

    [Range(0.01, 100000000)]
    public decimal Amount { get; set; }

    [Required]
    [MaxLength(200)]
    public string Description { get; set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    [RegularExpression(@"^[A-Za-z0-9\-_]{1, 50}$",
        ErrorMessage = "Reference must be 1-50 alphanumeric characters, hyphens, or underscores.")]
    public string Reference { get; set; } = string.Empty;
}
