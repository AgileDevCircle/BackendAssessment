using BackendAssessment.Options;
using BackendAssessment.Services;
using Microsoft.Extensions.Options;

namespace BackendAssessment.Tests.Unit;

public sealed class AesEncryptionServiceTests
{
    private static AesEncryptionService CreateService()
    {
        var options = Microsoft.Extensions.Options.Options.Create(new EncryptionOptions
        {
            AesKey = "ABCDEF0123456789ABCDEF0123456789"
        });

        return new AesEncryptionService(options);
    }

    [Fact]
    public void EncryptDecrypt_RoundTrip_Succeeds()
    {
        var service = CreateService();
        const string plainText = "Highly sensitive payload";

        var cipherText = service.Encrypt(plainText);
        var decrypted = service.Decrypt(cipherText);

        Assert.NotEqual(plainText, cipherText);
        Assert.Equal(plainText, decrypted);
    }

    [Fact]
    public void Decrypt_InvalidPayload_Throws()
    {
        var service = CreateService();

        Assert.Throws<InvalidOperationException>(() => service.Decrypt("not_base64"));
    }
}
