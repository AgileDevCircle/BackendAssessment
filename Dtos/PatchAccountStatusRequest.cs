using System.ComponentModel.DataAnnotations;

namespace BackendAssessment.Dtos;

public sealed class PatchAccountStatusRequest
{
    public bool IsActive { get; set; }

    [MaxLength(100)]
    public string? Reason { get; }
}