using System.Security.Cryptography;
using System.Text;
using BackendAssessment.Options;
using BackendAssessment.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace BackendAssessment.Services;

/// <summary>
/// AES-256-GCM encryption service with key versioning and tamper detection.
///
/// Payload wire format (Base64 of):
///   [1 byte  ] version_tag_length  (N)
///   [N bytes ] version_tag         (UTF-8 key identifier, e.g. "v1")
///   [12 bytes] nonce
///   [16 bytes] authentication tag  (GCM tag — provides tamper detection)
///   [n bytes ] ciphertext
///
/// The GCM authentication tag covers both the nonce and ciphertext, so any
/// modification to either field causes decryption to throw and fail closed.
/// </summary>
public sealed class AesEncryptionService : IAesEncryptionService
{
    private readonly string _currentKeyId;
    private readonly IReadOnlyDictionary<string, byte[]> _keys;

    public AesEncryptionService(IOptions<EncryptionOptions> encryptionOptions)
    {
        var opts = encryptionOptions.Value;

        var keyMap = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        foreach (var (id, b64) in opts.Keys)
        {
            keyMap[id] = ResolveKeyBytes(b64, id);
        }

        if (keyMap.Count == 0 && !string.IsNullOrWhiteSpace(opts.AesKey))
        {
            keyMap["v1"] = ResolveKeyBytes(opts.AesKey, "v1");
        }

        if (keyMap.Count == 0)
        {
            throw new InvalidOperationException("No encryption keys are configured. Provide at least one key under Encryption:Keys.");
        }

        _currentKeyId = opts.CurrentKeyId;

        if (!keyMap.ContainsKey(_currentKeyId))
        {
            throw new InvalidOperationException($"Current key id '{_currentKeyId}' is not present in the configured key map.");
        }

        _keys = keyMap;
    }

    public string Encrypt(string plainText)
    {
        if (string.IsNullOrWhiteSpace(plainText))
            throw new ArgumentException("Plain text is required.", nameof(plainText));

        var keyBytes = _keys[_currentKeyId];
        var versionBytes = Encoding.UTF8.GetBytes(_currentKeyId);

        if (versionBytes.Length > 255)
            throw new InvalidOperationException("Key identifier must not exceed 255 UTF-8 bytes.");

        var nonce = RandomNumberGenerator.GetBytes(12);
        var plainBytes = Encoding.UTF8.GetBytes(plainText);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[16];

        using var aes = new AesGcm(keyBytes, 16);
        aes.Encrypt(nonce, plainBytes, cipherBytes, tag);

        var payload = new byte[1 + versionBytes.Length + 12 + 16 + cipherBytes.Length];
        var offset = 0;

        payload[offset++] = (byte)versionBytes.Length;
        Buffer.BlockCopy(versionBytes, 0, payload, offset, versionBytes.Length);
        offset += versionBytes.Length;

        Buffer.BlockCopy(nonce, 0, payload, offset, 12);
        offset += 12;

        Buffer.BlockCopy(tag, 0, payload, offset, 16);
        offset += 16;

        Buffer.BlockCopy(cipherBytes, 0, payload, offset, cipherBytes.Length);

        return Convert.ToBase64String(payload);
    }

    public string Decrypt(string cipherText)
    {
        if (string.IsNullOrWhiteSpace(cipherText))
            throw new ArgumentException("Cipher text is required.", nameof(cipherText));

        byte[] payload;
        try
        {
            payload = Convert.FromBase64String(cipherText);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException("Unable to decrypt payload.");
        }

        if (payload.Length < 30)
            throw new InvalidOperationException("Unable to decrypt payload.");

        var offset = 0;
        var versionLen = payload[offset++];

        if (payload.Length < 1 + versionLen + 12 + 16)
            throw new InvalidOperationException("Unable to decrypt payload.");

        var keyId = Encoding.UTF8.GetString(payload, offset, versionLen);
        offset += versionLen;

        if (!_keys.TryGetValue(keyId, out var keyBytes))
        {
            throw new InvalidOperationException("Unable to decrypt payload.");
        }

        var nonce = payload[offset..(offset + 12)];
        offset += 12;

        var tag = payload[offset..(offset + 16)];
        offset += 16;

        var cipherBytes = payload[offset..];
        var plainBytes = new byte[cipherBytes.Length];

        try
        {
            using var aes = new AesGcm(keyBytes, 16);
            aes.Decrypt(nonce, cipherBytes, tag, plainBytes);
            return Encoding.UTF8.GetString(plainBytes);
        }
        catch (CryptographicException)
        {
            throw new InvalidOperationException("Unable to decrypt payload.");
        }
    }

    // ---------------------------------------------------------------------------
    // Private helpers
    // ---------------------------------------------------------------------------

    /// <summary>
    /// Resolves a key value that may be stored as a raw 32-char ASCII string (dev convenience)
    /// or as a Base64-encoded byte array (production).
    /// </summary>
    private static byte[] ResolveKeyBytes(string value, string id)
    {
        try
        {
            var b = Convert.FromBase64String(value);
            if (b.Length == 32) return b;
        }
        catch (FormatException) { /* fall through to UTF-8 */ }

        var raw = Encoding.UTF8.GetBytes(value);
        if (raw.Length != 32)
            throw new InvalidOperationException(
                $"Encryption key '{id}' must resolve to exactly 32 bytes. Got {raw.Length}.");

        return raw;
    }
}
