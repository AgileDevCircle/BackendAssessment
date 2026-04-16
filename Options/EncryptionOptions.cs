namespace BackendAssessment.Options;

public sealed class EncryptionOptions
{
    public const string SectionName = "Encryption";

    // For assessment simplicity this key is configured in appsettings; in production use a secret store.
    public string AesKey { get; set; } = "ABCDEF0123456789ABCDEF0123456789";
}
