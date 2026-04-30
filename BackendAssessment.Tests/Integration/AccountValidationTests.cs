// AccountValidationTests.cs
// ─────────────────────────────────────────────────────────────────────────────
// Integration tests covering:
//   • Input validation + model binding (status codes, problem details)
//   • PATCH /api/accounts/{id}/status correctness
//   • DailyTransferLimit field in create/read
//   • Pagination on transaction listing
//   • Duplicate account number rejection (409)
//   • Inactive account transaction block
// ─────────────────────────────────────────────────────────────────────────────
using BackendAssessment.Dtos;
using BackendAssessment.Tests.Helpers;
using System.Net;
using System.Text.Json;
namespace BackendAssessment.Tests.Integration;

public sealed class AccountValidationTests(TestWebApplicationFactory factory)
    : IClassFixture<TestWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    // ── Helpers ───────────────────────────────────────────────────────────────

    private async Task<int> CreateAccountAsync(
        string accountNumber = "500000001",
        string accountName = "Validation Test Account",
        decimal dailyLimit = 5000m)
    {
        using var _ = await TestAuthHelper.AuthenticateAsAdminAsync(_client);

        var response = await _client.PostAsJsonAsync("/api/accounts", new
        {
            accountNumber = accountNumber,
            accountName = accountName,
            accountType = "Savings",
            currencyCode = "USD",
            openingBalance = 10_000m,
            dailyTransferLimit = dailyLimit
        });

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<BankAccountResponse>>();
        return body!.Data!.Id;
    }

    // ── Create validations ────────────────────────────────────────────────────

    [Fact]
    public async Task CreateAccount_MissingRequiredFields_Returns400()
    {
        // WHAT: posting an empty body should fail model validation and return 400.
        using var _ = await TestAuthHelper.AuthenticateAsAdminAsync(_client);
        var response = await _client.PostAsJsonAsync("/api/accounts", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("abc")]           // too short (< 6 digits)
    [InlineData("1234567890123456789012")] // too long (> 20 digits)
    [InlineData("12345A")]        // non-digit character
    public async Task CreateAccount_InvalidAccountNumber_Returns400(string accountNumber)
    {
        // WHAT: account numbers must be 6-20 digits only.
        using var _ = await TestAuthHelper.AuthenticateAsAdminAsync(_client);

        var response = await _client.PostAsJsonAsync("/api/accounts", new
        {
            accountNumber,
            accountName = "Test",
            accountType = "Savings",
            currencyCode = "USD",
            openingBalance = 0,
            dailyTransferLimit = 5000
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("Unknown")]  // not in allowed set
    [InlineData("")]         // empty
    [InlineData("savings")]  // case-sensitive check
    public async Task CreateAccount_InvalidAccountType_Returns400(string accountType)
    {
        using var _ = await TestAuthHelper.AuthenticateAsAdminAsync(_client);

        var response = await _client.PostAsJsonAsync("/api/accounts", new
        {
            accountNumber = "500001001",
            accountName = "Type Test",
            accountType,
            currencyCode = "USD",
            openingBalance = 0,
            dailyTransferLimit = 5000
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateAccount_DuplicateAccountNumber_Returns409()
    {
        // WHAT: posting the same account number twice must return 409 Conflict,
        // not 500 or a DB exception leaking through.
        await CreateAccountAsync("500000099");

        using var _ = await TestAuthHelper.AuthenticateAsAdminAsync(_client);

        var response = await _client.PostAsJsonAsync("/api/accounts", new
        {
            accountNumber = "500000099",
            accountName = "Duplicate",
            accountType = "Savings",
            currencyCode = "USD",
            openingBalance = 0,
            dailyTransferLimit = 5000
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task CreateAccount_DailyTransferLimitPersisted_MatchesResponse()
    {
        // WHAT: verifies the new DailyTransferLimit field is stored and returned.
        using var _ = await TestAuthHelper.AuthenticateAsAdminAsync(_client);

        var response = await _client.PostAsJsonAsync("/api/accounts", new
        {
            accountNumber = "500000100",
            accountName = "Limit Test Account",
            accountType = "Checking",
            currencyCode = "USD",
            openingBalance = 0,
            dailyTransferLimit = 12_500m
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<BankAccountResponse>>();

        Assert.NotNull(body?.Data);
        Assert.Equal(12_500m, body!.Data!.DailyTransferLimit);
    }

    // ── PATCH /status ─────────────────────────────────────────────────────────

    [Fact]
    public async Task PatchStatus_ActiveAccount_CanBeDeactivated()
    {
        var accountId = await CreateAccountAsync("500000200");

        using var _ = await TestAuthHelper.AuthenticateAsManagerAsync(_client);

        var response = await _client.PatchAsJsonAsync(
            $"/api/accounts/{accountId}/status",
            new { isActive = false, reason = "Compliance hold" });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        // Verify the change is reflected in a subsequent GET
        var getResponse = await _client.GetAsync($"/api/accounts/{accountId}");
        var account = await getResponse.Content.ReadFromJsonAsync<ApiResponse<BankAccountResponse>>();
        Assert.False(account!.Data!.IsActive);
    }

    [Fact]
    public async Task PatchStatus_NonExistentAccount_Returns404()
    {
        using var _ = await TestAuthHelper.AuthenticateAsManagerAsync(_client);

        var response = await _client.PatchAsJsonAsync(
            "/api/accounts/999999/status",
            new { isActive = false });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PatchStatus_MissingBody_Returns400()
    {
        // WHAT: PATCH with an empty body must fail model validation, not 500.
        using var _ = await TestAuthHelper.AuthenticateAsManagerAsync(_client);

        var response = await _client.PatchAsJsonAsync("/api/accounts/1/status", new { });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ── Transaction validations ───────────────────────────────────────────────

    [Fact]
    public async Task CreateTransaction_OnInactiveAccount_Returns400()
    {
        // WHAT: posting a transaction to an inactive account must be rejected.
        var accountId = await CreateAccountAsync("500000300");

        // Deactivate it
        using (var _ = await TestAuthHelper.AuthenticateAsManagerAsync(_client))
        {
            await _client.PatchAsJsonAsync(
                $"/api/accounts/{accountId}/status",
                new { isActive = false });
        }

        // Attempt to post a transaction
        using var __ = await TestAuthHelper.AuthenticateAsManagerAsync(_client);
        var txnResponse = await _client.PostAsJsonAsync(
            $"/api/accounts/{accountId}/transactions",
            new
            {
                transactionType = "Credit",
                amount = 100m,
                description = "Should be blocked",
                reference = "TXN-BLOCKED-01"
            });

        Assert.Equal(HttpStatusCode.BadRequest, txnResponse.StatusCode);
    }

    [Fact]
    public async Task CreateTransaction_InsufficientFunds_Returns400()
    {
        // WHAT: a debit exceeding the account balance must return 400, not 500.
        var accountId = await CreateAccountAsync("500000400");

        using var _ = await TestAuthHelper.AuthenticateAsManagerAsync(_client);
        var response = await _client.PostAsJsonAsync(
            $"/api/accounts/{accountId}/transactions",
            new
            {
                transactionType = "Debit",
                amount = 999_999m,   // far exceeds 10,000 opening balance
                description = "Overdraft attempt",
                reference = "TXN-INSUF-01"
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateTransaction_DuplicateReference_Returns409()
    {
        // WHAT: using the same reference twice on the same account must be rejected.
        var accountId = await CreateAccountAsync("500000500");

        using var _ = await TestAuthHelper.AuthenticateAsManagerAsync(_client);

        var payload = new
        {
            transactionType = "Credit",
            amount = 100m,
            description = "Initial credit",
            reference = "TXN-DUP-REF-01"
        };

        var first = await _client.PostAsJsonAsync($"/api/accounts/{accountId}/transactions", payload);
        var second = await _client.PostAsJsonAsync($"/api/accounts/{accountId}/transactions", payload);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Theory]
    [InlineData(0)]      // zero amount
    [InlineData(-100)]   // negative amount
    public async Task CreateTransaction_InvalidAmount_Returns400(decimal amount)
    {
        var accountId = await CreateAccountAsync("500000600");

        using var _ = await TestAuthHelper.AuthenticateAsManagerAsync(_client);
        var response = await _client.PostAsJsonAsync(
            $"/api/accounts/{accountId}/transactions",
            new
            {
                transactionType = "Credit",
                amount,
                description = "Bad amount",
                reference = "TXN-BADAMT-01"
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetTransactions_Pagination_ReturnsCorrectPage()
    {
        // WHAT: verifies the pagination parameters are applied and the response
        // is bounded (no unbounded queries).
        var accountId = await CreateAccountAsync("500000700");

        // Post 5 transactions
        using var mgr = await TestAuthHelper.AuthenticateAsManagerAsync(_client);
        for (var i = 1; i <= 5; i++)
        {
            await _client.PostAsJsonAsync(
                $"/api/accounts/{accountId}/transactions",
                new
                {
                    transactionType = "Credit",
                    amount = 10m * i,
                    description = $"Page test txn {i}",
                    reference = $"TXN-PAGE-{i:D3}"
                });
        }

        var response = await _client.GetAsync(
            $"/api/accounts/{accountId}/transactions?page=1&pageSize=2");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var page = await response.Content.ReadFromJsonAsync<ApiPageResponse<JsonElement>>();

        Assert.NotNull(page);
        Assert.True(page.Items.Count <= 2, $"Page size 2 must return at most 2 items, got {page.Items.Count}");
    }

    // ── DailyTransferLimit enforcement ────────────────────────────────────────

    [Fact]
    public async Task CreateTransaction_ExceedsDailyLimit_Returns400()
    {
        // WHAT: a debit that would push today's total debits past DailyTransferLimit
        // must be rejected with 400 — even if the balance is sufficient.
        var accountId = await CreateAccountAsync("500000800", dailyLimit: 500m);

        using var _ = await TestAuthHelper.AuthenticateAsManagerAsync(_client);

        // First debit: 400 → accepted (400 < 500)
        var first = await _client.PostAsJsonAsync(
            $"/api/accounts/{accountId}/transactions",
            new
            {
                transactionType = "Debit",
                amount = 400m,
                description = "First debit",
                reference = "TXN-LIMIT-01"
            });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        // Second debit: 200 → 400+200=600 > 500 → rejected
        var second = await _client.PostAsJsonAsync(
            $"/api/accounts/{accountId}/transactions",
            new
            {
                transactionType = "Debit",
                amount = 200m,
                description = "Limit breach debit",
                reference = "TXN-LIMIT-02"
            });
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
    }

    [Fact]
    public async Task CreateTransaction_CreditDoesNotCountTowardDailyLimit()
    {
        // WHAT: the daily limit applies to debits only.
        // Large credits must not be blocked.
        var accountId = await CreateAccountAsync("500000900", dailyLimit: 500m);

        using var _ = await TestAuthHelper.AuthenticateAsManagerAsync(_client);
        var response = await _client.PostAsJsonAsync(
            $"/api/accounts/{accountId}/transactions",
            new
            {
                transactionType = "Credit",
                amount = 9_000m,
                description = "Large credit",
                reference = "TXN-CREDIT-LIMIT-01"
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }
}