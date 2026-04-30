// AuthAuthorizationTests.cs
// ─────────────────────────────────────────────────────────────────────────────
// Integration tests covering:
//   • Authentication: login success, wrong password, unknown user
//   • RBAC: correct role admitted, lower role rejected (403), no token (401)
//   • Privilege escalation: analyst trying manager/admin-only endpoints
//   • Token replay: expired / tampered token handling
// ─────────────────────────────────────────────────────────────────────────────
using BackendAssessment.Dtos;
using BackendAssessment.Tests.Helpers;
using System.Net;
using System.Net.Http.Headers;

namespace BackendAssessment.Tests.Integration;

public sealed class AuthAuthorizationTests(TestWebApplicationFactory factory)
    : IClassFixture<TestWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    // ── Authentication ────────────────────────────────────────────────────────

    [Fact]
    public async Task Login_ValidAdminCredentials_Returns200WithToken()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            username = TestAuthHelper.AdminUser,
            password = TestAuthHelper.AdminPassword
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<AuthResponse>>();
        Assert.NotNull(body?.Data);
        Assert.False(string.IsNullOrEmpty(body!.Data!.AccessToken), "Response must include accessToken");
        Assert.NotEqual(default, body!.Data!.ExpiresUtc);
    }

    [Fact]
    public async Task Login_WrongPassword_Returns401()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            username = TestAuthHelper.AdminUser,
            password = "WrongPassword!"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_UnknownUser_Returns401()
    {
        // WHAT: unknown username must return the same 401 as a bad password
        // — no difference that would reveal whether the username exists.
        var response = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "ghost_user",
            password = "irrelevant"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_EmptyCredentials_Returns400()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "",
            password = ""
        });

        // Model validation rejects empty required fields
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ── No token → 401 ───────────────────────────────────────────────────────

    [Theory]
    [InlineData("GET", "/api/accounts")]
    [InlineData("POST", "/api/accounts")]
    [InlineData("GET", "/api/accounts/1")]
    [InlineData("DELETE", "/api/accounts/1")]
    [InlineData("POST", "/api/reconciliation/run")]
    public async Task ProtectedEndpoint_NoToken_Returns401(string method, string path)
    {
        // WHAT: every protected endpoint must reject unauthenticated requests.
        _client.DefaultRequestHeaders.Authorization = null;
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ── RBAC: Admin-only endpoints ────────────────────────────────────────────

    [Fact]
    public async Task CreateAccount_AsAdmin_Returns201()
    {
        using var _ = await TestAuthHelper.AuthenticateAsAdminAsync(_client);

        var response = await _client.PostAsJsonAsync("/api/accounts", new
        {
            accountNumber = "199000001",
            accountName = "RBAC Test Account",
            accountType = "Savings",
            currencyCode = "USD",
            openingBalance = 0,
            dailyTransferLimit = 5000
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task CreateAccount_AsManager_Returns403()
    {
        // WHAT: Manager role must not be able to create accounts (AdminOnly policy).
        using var _ = await TestAuthHelper.AuthenticateAsManagerAsync(_client);

        var response = await _client.PostAsJsonAsync("/api/accounts", new
        {
            accountNumber = "199000099",
            accountName = "Forbidden Account",
            accountType = "Savings",
            currencyCode = "USD",
            openingBalance = 0,
            dailyTransferLimit = 5000
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task DeleteAccount_AsManager_Returns403()
    {
        // Manager role cannot delete — AdminOnly endpoint.
        using var _ = await TestAuthHelper.AuthenticateAsManagerAsync(_client);
        var response = await _client.DeleteAsync("/api/accounts/1");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task DeleteAccount_AsAnalyst_Returns403()
    {
        // Analyst (User role) cannot delete — AdminOnly endpoint.
        using var _ = await TestAuthHelper.AuthenticateAsAnalystAsync(_client);
        var response = await _client.DeleteAsync("/api/accounts/1");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ReconciliationRun_AsManager_Returns403()
    {
        // WHAT: Reconciliation is AdminOnly. Manager must be rejected.
        using var _ = await TestAuthHelper.AuthenticateAsManagerAsync(_client);
        var response = await _client.PostAsync("/api/reconciliation/run", null);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ReconciliationRun_AsAdmin_Returns200()
    {
        using var _ = await TestAuthHelper.AuthenticateAsAdminAsync(_client);
        var response = await _client.PostAsync("/api/reconciliation/run", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // ── RBAC: ManagerOrAdmin endpoints ───────────────────────────────────────

    [Fact]
    public async Task GetTransactions_AsAnalyst_Returns403()
    {
        // WHAT: GetTransactions is ManagerOrAdmin. Analyst (User role) is rejected.
        using var _ = await TestAuthHelper.AuthenticateAsAnalystAsync(_client);
        var response = await _client.GetAsync("/api/accounts/1/transactions");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetTransactions_AsManager_Returns200OrNotFound()
    {
        // Manager can access the endpoint. Account 1 may not exist in a fresh DB.
        using var _ = await TestAuthHelper.AuthenticateAsManagerAsync(_client);
        var response = await _client.GetAsync("/api/accounts/1/transactions");
        Assert.True(
            response.StatusCode is HttpStatusCode.OK or HttpStatusCode.NotFound,
            $"Expected 200 or 404 but got {response.StatusCode}");
    }

    [Fact]
    public async Task PatchStatus_AsManager_Returns204OrNotFound()
    {
        // Manager can call PATCH /status. Accept 204 (patched) or 404 (no account).
        using var _ = await TestAuthHelper.AuthenticateAsManagerAsync(_client);
        var response = await _client.PatchAsJsonAsync("/api/accounts/1/status", new
        {
            isActive = true,
            reason = "Test activation"
        });
        Assert.True(
            response.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.NotFound,
            $"Expected 204 or 404 but got {response.StatusCode}");
    }

    [Fact]
    public async Task PatchStatus_AsAnalyst_Returns403()
    {
        // Analyst (User role) cannot patch status — ManagerOrAdmin policy.
        using var _ = await TestAuthHelper.AuthenticateAsAnalystAsync(_client);
        var response = await _client.PatchAsJsonAsync("/api/accounts/1/status", new
        {
            isActive = false
        });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // ── Crypto endpoint RBAC ──────────────────────────────────────────────────

    [Fact]
    public async Task Encrypt_AsAnalyst_Returns403()
    {
        // WHAT: CryptoController requires ManagerOrAdmin.
        // Analyst (User role) must be rejected — encryption is a privileged op.
        using var _ = await TestAuthHelper.AuthenticateAsAnalystAsync(_client);
        var response = await _client.PostAsJsonAsync("/api/crypto/encrypt", new
        {
            plainText = "should be forbidden"
        });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Encrypt_AsManager_Returns200()
    {
        using var _ = await TestAuthHelper.AuthenticateAsManagerAsync(_client);
        var response = await _client.PostAsJsonAsync("/api/crypto/encrypt", new
        {
            plainText = "manager can encrypt"
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // ── Tampered / invalid token ──────────────────────────────────────────────

    [Fact]
    public async Task GetAccounts_TamperedToken_Returns401()
    {
        // WHAT: a syntactically valid JWT with its signature replaced must be
        // rejected. ClockSkew=Zero and ValidateIssuerSigningKey=true ensure this.
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxIn0.INVALIDSIGNATURE");

        var response = await _client.GetAsync("/api/accounts");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetAccounts_GarbageToken_Returns401()
    {
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", "not.a.jwt");

        var response = await _client.GetAsync("/api/accounts");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}