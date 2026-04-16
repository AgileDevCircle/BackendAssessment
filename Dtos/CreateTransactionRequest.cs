using System.ComponentModel.DataAnnotations;

namespace BackendAssessment.Dtos;

public sealed class CreateTransactionRequest
{
    [Required]
    [MaxLength(10)]
    public string TransactionType { get; set; } = "Credit";

    [Range(0.01, 100000000)]
    public decimal Amount { get; set; }

    [Required]
    [MaxLength(200)]
    public string Description { get; set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    public string Reference { get; set; } = string.Empty;
}
