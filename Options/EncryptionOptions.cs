namespace BackendAssessment.Options;

public sealed class EncryptionOptions
{
    public const string SectionName = "Encryption";
    /// <summary>
    /// Current active key identifier. Used as the version tag in encrypted payloads.
    /// In non-development environments this should match a key loaded from a secret store.
    /// </summary>
    public string CurrentKeyId { get; set; } = "v1";

    /// <summary>
    /// Map of keyId -> base64-encoded 32-byte AES key.
    /// Allows backward-compatible decryption of payloads encrypted under older key versions.
    /// In non-development environments populate via environment variables or a vault provider.
    /// Example: { "v1": "base64key...", "v0": "base64legacykey..." }
    /// </summary>
    public Dictionary<string, string> Keys { get; set; } = new();

    /// <summary>
    /// Convenience property kept for development-only appsettings compatibility.
    /// If set and Keys is empty, a "v1" entry is synthesised from this value.
    /// </summary>
    public string AesKey { get; set; } = string.Empty;

    // For assessment simplicity this key is configured in appsettings; in production use a secret store.
   // public string AesKey { get; set; } = "ABCDEF0123456789ABCDEF0123456789";
}
