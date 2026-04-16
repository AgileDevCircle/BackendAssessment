using System.Security.Cryptography;
using System.Text;
using BackendAssessment.Options;
using Microsoft.Extensions.Options;

namespace BackendAssessment.Services;

public sealed class AesEncryptionService(IOptions<EncryptionOptions> encryptionOptions) : IAesEncryptionService
{
    private readonly byte[] _keyBytes = Encoding.UTF8.GetBytes(encryptionOptions.Value.AesKey);

    public string Encrypt(string plainText)
    {
        if (string.IsNullOrWhiteSpace(plainText))
        {
            throw new ArgumentException("Plain text is required.", nameof(plainText));
        }

        if (_keyBytes.Length != 32)
        {
            throw new InvalidOperationException("AES key must be 32 bytes.");
        }

        var nonce = RandomNumberGenerator.GetBytes(12);
        var plainBytes = Encoding.UTF8.GetBytes(plainText);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[16];

        using var aes = new AesGcm(_keyBytes, 16);
        aes.Encrypt(nonce, plainBytes, cipherBytes, tag);

        var payload = new byte[nonce.Length + tag.Length + cipherBytes.Length];
        Buffer.BlockCopy(nonce, 0, payload, 0, nonce.Length);
        Buffer.BlockCopy(tag, 0, payload, nonce.Length, tag.Length);
        Buffer.BlockCopy(cipherBytes, 0, payload, nonce.Length + tag.Length, cipherBytes.Length);

        return Convert.ToBase64String(payload);
    }

    public string Decrypt(string cipherText)
    {
        if (string.IsNullOrWhiteSpace(cipherText))
        {
            throw new ArgumentException("Cipher text is required.", nameof(cipherText));
        }

        if (_keyBytes.Length != 32)
        {
            throw new InvalidOperationException("AES key must be 32 bytes.");
        }

        byte[] payload;
        try
        {
            payload = Convert.FromBase64String(cipherText);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException("Cipher text payload is invalid base64.");
        }

        if (payload.Length < 28)
        {
            throw new InvalidOperationException("Cipher text payload is too short.");
        }

        var nonce = payload[..12];
        var tag = payload[12..28];
        var cipherBytes = payload[28..];
        var plainBytes = new byte[cipherBytes.Length];

        try
        {
            using var aes = new AesGcm(_keyBytes, 16);
            aes.Decrypt(nonce, cipherBytes, tag, plainBytes);
            return Encoding.UTF8.GetString(plainBytes);
        }
        catch (CryptographicException)
        {
            throw new InvalidOperationException("Unable to decrypt payload.");
        }
    }
}
