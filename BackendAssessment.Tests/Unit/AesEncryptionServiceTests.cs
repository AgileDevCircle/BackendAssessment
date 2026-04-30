// AesEncryptionServiceTests.cs
// ─────────────────────────────────────────────────────────────────────────────
// Unit tests for AesEncryptionService covering:
//   1. Normal round-trip encrypt → decrypt
//   2. Key versioning: payload produced by v0 can be decrypted when v0 is present
//   3. Tamper detection: modifying any byte of the ciphertext throws (GCM tag)
//   4. Unknown key version: fail closed without leaking key inventory
//   5. Malformed / truncated base64: fail closed
//   6. Empty input guards
//   7. Configuration validation (missing key, key length != 32 bytes)
//   8. Non-development key source strategy (env-var injection)
// ─────────────────────────────────────────────────────────────────────────────
//using BackendAssessment.Options;
using BackendAssessment.Options;
using BackendAssessment.Services;
using Microsoft.Extensions.Options;

namespace BackendAssessment.Tests.Unit;

public sealed class AesEncryptionServiceTests
{
    // ── Factories ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Single-key service — current key is v1 (32 ASCII bytes).
    /// Matches the development/test appsettings convenience format.
    /// </summary>
    private static AesEncryptionService CreateSingleKeyService(string? keyId = "v1") =>
        new(Microsoft.Extensions.Options.Options.Create(new EncryptionOptions
        {
            CurrentKeyId = keyId!,
            Keys = new Dictionary<string, string>
            {
                // 32-character ASCII string → resolves to 32 UTF-8 bytes
                ["v1"] = "ABCDEF0123456789ABCDEF0123456789"
            }
        }));

    /// <summary>
    /// Two-key service — v0 is the legacy key, v1 is active.
    /// Used to verify backward-compatible decryption.
    /// </summary>
    private static AesEncryptionService CreateTwoKeyService(string currentKeyId = "v1") =>
        new(Microsoft.Extensions.Options.Options.Create(new EncryptionOptions
        {
            CurrentKeyId = currentKeyId,
            Keys = new Dictionary<string, string>
            {
                ["v0"] = "00000000000000000000000000000001",  // legacy
                ["v1"] = "ABCDEF0123456789ABCDEF0123456789"  // current
            }
        }));

    // ── 1. Normal round-trip ──────────────────────────────────────────────────

    [Fact]
    public void Encrypt_ThenDecrypt_ReturnsSamePlainText()
    {
        // WHAT: verifies the fundamental encrypt → decrypt round-trip works.
        var svc = CreateSingleKeyService();
        const string plainText = "Highly sensitive payload";

        var cipher = svc.Encrypt(plainText);
        var result = svc.Decrypt(cipher);

        Assert.Equal(plainText, result);
    }

    [Fact]
    public void Encrypt_ProducesDifferentOutputEachCall_DueToRandomNonce()
    {
        // WHAT: AES-GCM uses a random 12-byte nonce per call.
        // Two encryptions of the same plainText must not be identical
        // (deterministic ciphertext would leak information about repeated messages).
        var svc = CreateSingleKeyService();
        const string plainText = "same input";

        var c1 = svc.Encrypt(plainText);
        var c2 = svc.Encrypt(plainText);

        Assert.NotEqual(c1, c2);
    }

    [Fact]
    public void Encrypt_OutputContainsVersionPrefix()
    {
        // WHAT: confirms the versioned payload format is produced.
        // The first bytes of the decoded payload encode the key id length + id.
        var svc = CreateSingleKeyService();
        var cipher = svc.Encrypt("hello");
        var bytes = Convert.FromBase64String(cipher);

        // byte[0] = versionLen; bytes[1..versionLen] = version id ("v1" = 2 bytes)
        var versionLen = bytes[0];
        var versionId = System.Text.Encoding.UTF8.GetString(bytes, 1, versionLen);

        Assert.Equal("v1", versionId);
    }

    // ── 2. Key versioning / backward-compat decryption ───────────────────────

    [Fact]
    public void Decrypt_PayloadEncryptedWithLegacyKey_SucceedsWhenKeyPresent()
    {
        // WHAT: a payload produced by the v0 key can still be decrypted when
        // the service is configured with both v0 and v1.
        // This simulates key rotation: new encryptions use v1, old payloads
        // still in the database (encrypted under v0) remain readable.
        var legacySvc = CreateTwoKeyService(currentKeyId: "v0");  // encrypts with v0
        var currentSvc = CreateTwoKeyService(currentKeyId: "v1");  // decrypts with v0 or v1

        const string plainText = "legacy data still in database";
        var legacyCipher = legacySvc.Encrypt(plainText);   // tagged "v0"

        // Current service has v0 in its key map → must succeed
        var decrypted = currentSvc.Decrypt(legacyCipher);

        Assert.Equal(plainText, decrypted);
    }

    [Fact]
    public void Decrypt_PayloadEncryptedWithCurrentKey_SucceedsNormally()
    {
        // WHAT: standard decryption with matching active key version works.
        var svc = CreateTwoKeyService();
        var cipher = svc.Encrypt("new data");
        Assert.Equal("new data", svc.Decrypt(cipher));
    }

    // ── 3. Tamper detection ───────────────────────────────────────────────────

    [Fact]
    public void Decrypt_TamperedCiphertext_ThrowsInvalidOperation()
    {
        // WHAT: AES-GCM includes a 16-byte authentication tag. Any modification
        // to the ciphertext portion causes tag verification to fail.
        // The service must throw InvalidOperationException (fail closed),
        // not return a garbage plaintext or expose the decryption error details.
        var svc = CreateSingleKeyService();
        var cipher = svc.Encrypt("tamper me");

        // Flip a byte near the end of the payload (ciphertext region)
        var bytes = Convert.FromBase64String(cipher);
        bytes[^1] ^= 0xFF;
        var tampered = Convert.ToBase64String(bytes);

        Assert.Throws<InvalidOperationException>(() => svc.Decrypt(tampered));
    }

    [Fact]
    public void Decrypt_TamperedNonce_ThrowsInvalidOperation()
    {
        // WHAT: modifying the nonce (bytes 1+versionLen .. +12) also fails
        // because the GCM tag was computed over the original nonce.
        var svc = CreateSingleKeyService();
        var cipher = svc.Encrypt("nonce tamper test");
        var bytes = Convert.FromBase64String(cipher);

        // versionLen is bytes[0]; nonce starts at offset 1+versionLen
        var nonceStart = 1 + bytes[0];
        bytes[nonceStart] ^= 0xAB;

        Assert.Throws<InvalidOperationException>(() =>
            svc.Decrypt(Convert.ToBase64String(bytes)));
    }

    [Fact]
    public void Decrypt_TamperedTag_ThrowsInvalidOperation()
    {
        // WHAT: modifying the 16-byte GCM tag itself must also fail.
        var svc = CreateSingleKeyService();
        var cipher = svc.Encrypt("tag tamper test");
        var bytes = Convert.FromBase64String(cipher);

        // tag starts at offset 1 + versionLen + 12 (nonce length)
        var tagStart = 1 + bytes[0] + 12;
        bytes[tagStart] ^= 0xFF;

        Assert.Throws<InvalidOperationException>(() =>
            svc.Decrypt(Convert.ToBase64String(bytes)));
    }

    // ── 4. Unknown key version ────────────────────────────────────────────────

    [Fact]
    public void Decrypt_UnknownKeyVersion_FailsClosedWithGenericMessage()
    {
        // WHAT: if the payload's embedded key id ("v99") is not in the key map,
        // the service must throw — NOT silently return null or expose which keys
        // are valid (which would aid an attacker enumerating key versions).
        var encSvc = CreateTwoKeyService(currentKeyId: "v1");

        // Manually craft a payload with key id "v99" to simulate a future
        // key version that the current service hasn't been configured with.
        var svcWithV99 = new AesEncryptionService(Microsoft.Extensions.Options.Options.Create(new EncryptionOptions
        {
            CurrentKeyId = "v99",
            Keys = new Dictionary<string, string>
            {
                ["v99"] = "FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF"
            }
        }));
        var unknownCipher = svcWithV99.Encrypt("unknown key version");

        // encSvc has v0 and v1 but not v99 → must fail closed
        var ex = Assert.Throws<InvalidOperationException>(
            () => encSvc.Decrypt(unknownCipher));

        // Confirm the error message does NOT leak key inventory
        Assert.DoesNotContain("v0", ex.Message);
        Assert.DoesNotContain("v1", ex.Message);
    }

    // ── 5. Malformed input ────────────────────────────────────────────────────

    [Fact]
    public void Decrypt_NonBase64Input_ThrowsInvalidOperation()
    {
        // WHAT: garbage input must not propagate a FormatException to the caller.
        // The service must translate it to InvalidOperationException (fail closed).
        var svc = CreateSingleKeyService();
        Assert.Throws<InvalidOperationException>(() => svc.Decrypt("not_valid_base64!!!"));
    }

    [Fact]
    public void Decrypt_TruncatedPayload_ThrowsInvalidOperation()
    {
        // WHAT: a payload that is valid base64 but too short to contain
        // version + nonce + tag must be rejected gracefully.
        var svc = CreateSingleKeyService();
        var tooShort = Convert.ToBase64String(new byte[] { 2, (byte)'v', (byte)'1', 0x00 });
        Assert.Throws<InvalidOperationException>(() => svc.Decrypt(tooShort));
    }

    [Fact]
    public void Decrypt_WrongKey_ThrowsInvalidOperation()
    {
        // WHAT: a payload encrypted with one key cannot be decrypted with a
        // different key of the same version — GCM tag mismatch → fail closed.
        var svcA = new AesEncryptionService(Microsoft.Extensions.Options.Options.Create(new EncryptionOptions
        {
            CurrentKeyId = "v1",
            Keys = new Dictionary<string, string> { ["v1"] = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA1" }
        }));
        var svcB = new AesEncryptionService(Microsoft.Extensions.Options.Options.Create(new EncryptionOptions
        {
            CurrentKeyId = "v1",
            Keys = new Dictionary<string, string> { ["v1"] = "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB2" }
        }));

        var cipher = svcA.Encrypt("secret");
        Assert.Throws<InvalidOperationException>(() => svcB.Decrypt(cipher));
    }

    // ── 6. Empty input guards ─────────────────────────────────────────────────

    [Fact]
    public void Encrypt_EmptyString_ThrowsArgumentException()
    {
        var svc = CreateSingleKeyService();
        Assert.Throws<ArgumentException>(() => svc.Encrypt(string.Empty));
    }

    [Fact]
    public void Decrypt_EmptyString_ThrowsArgumentException()
    {
        var svc = CreateSingleKeyService();
        Assert.Throws<ArgumentException>(() => svc.Decrypt(string.Empty));
    }

    // ── 7. Configuration validation ───────────────────────────────────────────

    [Fact]
    public void Constructor_NoKeysConfigured_ThrowsOnStartup()
    {
        // WHAT: the service should fail at startup (constructor) if no keys
        // are configured, rather than failing at the first Encrypt call.
        // This surfaces misconfiguration early (fail-fast principle).
        var emptyOpts = Microsoft.Extensions.Options.Options.Create(new EncryptionOptions
        {
            CurrentKeyId = "v1",
            Keys = new Dictionary<string, string>()
            // AesKey is also empty → no keys at all
        });

        Assert.Throws<InvalidOperationException>(() => new AesEncryptionService(emptyOpts));
    }

    [Fact]
    public void Constructor_CurrentKeyIdNotInMap_ThrowsOnStartup()
    {
        // WHAT: if CurrentKeyId = "v2" but only "v1" is in the map,
        // the constructor must throw — encrypting would silently use the wrong key.
        var opts = Microsoft.Extensions.Options.Options.Create(new EncryptionOptions
        {
            CurrentKeyId = "v2",
            Keys = new Dictionary<string, string> { ["v1"] = "ABCDEF0123456789ABCDEF0123456789" }
        });

        Assert.Throws<InvalidOperationException>(() => new AesEncryptionService(opts));
    }

    [Fact]
    public void Constructor_KeyNotExactly32Bytes_ThrowsOnStartup()
    {
        // WHAT: AES-256 requires a 32-byte key. A 16-byte value must be rejected
        // at startup rather than producing a weaker or broken cipher silently.
        var opts = Microsoft.Extensions.Options.Options.Create(new EncryptionOptions
        {
            CurrentKeyId = "v1",
            Keys = new Dictionary<string, string> { ["v1"] = "TooShortKey" }
        });

        Assert.Throws<InvalidOperationException>(() => new AesEncryptionService(opts));
    }

    // ── 8. Non-development key strategy (env-var injection) ──────────────────

    [Fact]
    public void Constructor_Base64EncodedKey_ResolvedCorrectly()
    {
        // WHAT: simulates the production key source strategy where a 32-byte key
        // is stored as a Base64 string in an environment variable or secret store,
        // then injected into EncryptionOptions:Keys via the config system.
        // The service must decode it correctly and support round-trip.
        var rawKey = new byte[32];
        new Random(42).NextBytes(rawKey);
        var b64Key = Convert.ToBase64String(rawKey);

        var svc = new AesEncryptionService(Microsoft.Extensions.Options.Options.Create(new EncryptionOptions
        {
            CurrentKeyId = "v1",
            Keys = new Dictionary<string, string> { ["v1"] = b64Key }
        }));

        const string plainText = "production key test";
        Assert.Equal(plainText, svc.Decrypt(svc.Encrypt(plainText)));
    }

    [Fact]
    public void LegacyAesKey_FallsBackToV1Entry()
    {
        // WHAT: the legacy single-key config (EncryptionOptions.AesKey) is still
        // supported for backward compatibility with existing deployments.
        // It is synthesised into a "v1" entry internally.
        var svc = new AesEncryptionService(Microsoft.Extensions.Options.Options.Create(new EncryptionOptions
        {
            CurrentKeyId = "v1",
            Keys = new Dictionary<string, string>(),          // empty
            AesKey = "ABCDEF0123456789ABCDEF0123456789"        // legacy field
        }));

        const string plainText = "legacy config still works";
        Assert.Equal(plainText, svc.Decrypt(svc.Encrypt(plainText)));
    }
}