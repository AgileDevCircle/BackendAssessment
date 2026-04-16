using System.ComponentModel.DataAnnotations;

namespace BackendAssessment.Dtos;

public sealed class EncryptRequest
{
    [Required]
    [MinLength(1)]
    [MaxLength(2048)]
    public string PlainText { get; set; } = string.Empty;
}

public sealed class EncryptResponse
{
    public string CipherText { get; set; } = string.Empty;
}

public sealed class DecryptRequest
{
    [Required]
    public string CipherText { get; set; } = string.Empty;
}

public sealed class DecryptResponse
{
    public string PlainText { get; set; } = string.Empty;
}
