using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace BackendAssessment.Tests.Helpers;

public sealed class TestWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"backend-assessment-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configBuilder) =>
        {
            var overrides = new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = $"Data Source={_dbPath}",
                ["Encryption:AesKey"] = "ABCDEF0123456789ABCDEF0123456789",
                // ── Encryption: two key versions ──────────────────────────
                // v0 is a "legacy" key used only in backward-compat tests.
                // v1 is the current active key used for all new encryptions.
                // Both are 32-byte ASCII strings (dev-convenience format).
                ["Encryption:CurrentKeyId"] = "v1",
                ["Encryption:Keys:v1"] = "ABCDEF0123456789ABCDEF0123456789",
                ["Encryption:Keys:v0"] = "00000000000000000000000000000001",  // legacy

                // ── JWT ───────────────────────────────────────────────────
                ["Jwt:Key"] = "TestSigningKeyThatIsAtLeast32Chars!",
                ["Jwt:Issuer"] = "BackendAssessmentTest",
                ["Jwt:Audience"] = "BackendAssessmentCandidates",
                ["Jwt:ExpirationMinutes"] = "60",

                // ── Cache: short TTLs so tests aren't stale ───────────────
                ["Cache:AccountsTtlSeconds"] = "5",
                ["Cache:AccountTransactionsTtlSeconds"] = "5",
                ["Cache:ExternalPostsTtlSeconds"] = "5",
            };

            configBuilder.AddInMemoryCollection(overrides);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && File.Exists(_dbPath))
            File.Delete(_dbPath);
    }

    public sealed class ApiResponse<T>
    {
        public bool Successful { get; set; }
        public string? Message { get; set; }
        public int StatusCode { get; set; }
        public T? Data { get; set; }
    }
}
