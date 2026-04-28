 // ReconciliationTests.cs
// ─────────────────────────────────────────────────────────────────────────────
// Integration tests for the ledger reconciliation endpoint covering:
//   1. Fresh DB with seeded accounts is balanced (zero mismatches)
//   2. A manually corrupted balance is detected and reported with full detail
//   3. Account with no transactions is not a false positive
//   4. Response shape contains all fields needed for operational triage
//   5. Reconciliation is idempotent (safe to call multiple times)
// ─────────────────────────────────────────────────────────────────────────────
using System.Net;
using System.Text.Json;
using BackendAssessment.Data;
using BackendAssessment.Dtos;
using BackendAssessment.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;

namespace BackendAssessment.Tests.Integration;

public sealed class ReconciliationTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public ReconciliationTests(TestWebApplicationFactory factory)
    {
        // Store the factory explicitly so we can access factory.Services
        // for direct DB manipulation in the corruption test.
        _factory = factory;
        _client = factory.CreateClient();
    }

    // ── 1. Seeded data is balanced ────────────────────────────────────────────

    [Fact]
    public async Task RunReconciliation_FreshSeedData_ReturnsZeroMismatches()
    {
        // WHAT: all seeded accounts have balances consistent with their
        // transaction history (see SeedData.cs for the arithmetic).
        // A freshly seeded DB should always reconcile cleanly.
        using var _ = await TestAuthHelper.AuthenticateAsAdminAsync(_client);

        var response = await _client.PostAsync("/api/reconciliation/run", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<ReconciliationResultResponse>();
        Assert.NotNull(result);
        Assert.True(result.AccountsChecked >= 0, "AccountsChecked must be non-negative");
        Assert.Equal(0, result.AccountsMismatched);
        Assert.Empty(result.Mismatches);
    }

    // ── 2. Corrupted balance is detected ─────────────────────────────────────

    [Fact]
    public async Task RunReconciliation_CorruptedBalance_MismatchDetected()
    {
        // WHAT: directly mutates an account's stored balance (simulating a bug
        // or out-of-band update that bypassed the transaction ledger), then
        // verifies the reconciliation endpoint reports it as a mismatch with
        // enough detail for operational triage.
        int accountId;

        // Step 1: Create a fresh account via the API
        using (var create = await TestAuthHelper.AuthenticateAsAdminAsync(_client))
        {
            var createResp = await _client.PostAsJsonAsync("/api/accounts", new
            {
                accountNumber = "700000001",
                accountName = "Reconciliation Mismatch Target",
                accountType = "Checking",
                currencyCode = "USD",
                openingBalance = 1_000m,
                dailyTransferLimit = 5_000m
            });
            createResp.EnsureSuccessStatusCode();
            var acc = await createResp.Content.ReadFromJsonAsync<BankAccountResponse>();
            accountId = acc!.Id;
        }

        // Step 2: Bypass the API and corrupt the balance directly in the DB
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var acct = db.BankAccounts.Single(a => a.Id == accountId);
            acct.Balance = 99_999m; // wrong — does not match transaction history
            db.SaveChanges();
        }

        // Step 3: Run reconciliation — must detect the mismatch
        using var _ = await TestAuthHelper.AuthenticateAsAdminAsync(_client);
        var response = await _client.PostAsync("/api/reconciliation/run", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<ReconciliationResultResponse>();
        Assert.NotNull(result);
        Assert.True(result.AccountsMismatched >= 1, "Should have detected at least one mismatch");

        var mismatch = result.Mismatches.SingleOrDefault(m => m.AccountId == accountId);
        Assert.NotNull(mismatch);
        Assert.Equal(99_999m, mismatch.StoredBalance);
        Assert.NotEqual(0m, mismatch.Discrepancy);
        Assert.NotEmpty(mismatch.AccountNumber);
    }

    // ── 3. Account with no transactions is not a false positive ──────────────

    [Fact]
    public async Task RunReconciliation_AccountWithNoTransactions_IsHandledGracefully()
    {
        // WHAT: accounts with zero transactions (opening balance is the full balance)
        // must not cause errors or appear as false positives.
        // Formula: stored = opening + 0 credits - 0 debits → discrepancy = 0. ✓
        using (var _ = await TestAuthHelper.AuthenticateAsAdminAsync(_client))
        {
            var createResp = await _client.PostAsJsonAsync("/api/accounts", new
            {
                accountNumber = "700000002",
                accountName = "Zero Transactions Account",
                accountType = "Savings",
                currencyCode = "USD",
                openingBalance = 500m,
                dailyTransferLimit = 1_000m
            });
            createResp.EnsureSuccessStatusCode();
        }

        using var admin = await TestAuthHelper.AuthenticateAsAdminAsync(_client);
        var response = await _client.PostAsync("/api/reconciliation/run", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<ReconciliationResultResponse>();
        Assert.NotNull(result);

        // The new account should not appear in mismatches
        var mismatch = result.Mismatches.Where(m => m.AccountNumber == "700000002").ToList();
        Assert.Empty(mismatch);
    }

    // ── 4. Response shape ─────────────────────────────────────────────────────

    [Fact]
    public async Task RunReconciliation_ResponseShape_ContainsAllRequiredFields()
    {
        // WHAT: confirms every field needed for operational triage is present
        // in the response payload. Missing fields would cause support tooling to fail.
        using var _ = await TestAuthHelper.AuthenticateAsAdminAsync(_client);

        var response = await _client.PostAsync("/api/reconciliation/run", null);
        var json = await response.Content.ReadAsStringAsync();

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.True(root.TryGetProperty("runAt", out var _), "Must include runAt");
        Assert.True(root.TryGetProperty("accountsChecked", out var _), "Must include accountsChecked");
        Assert.True(root.TryGetProperty("accountsMatched", out var _), "Must include accountsMatched");
        Assert.True(root.TryGetProperty("accountsMismatched", out var _), "Must include accountsMismatched");
        Assert.True(root.TryGetProperty("mismatches", out var  _), "Must include mismatches array");
    }

    // ── 5. Idempotency ────────────────────────────────────────────────────────

    [Fact]
    public async Task RunReconciliation_CalledTwice_ProducesConsistentResults()
    {
        // WHAT: reconciliation must be safe to call multiple times without
        // mutating state. Both runs must report the same mismatch count.
        using var _ = await TestAuthHelper.AuthenticateAsAdminAsync(_client);

        var r1 = await _client.PostAsync("/api/reconciliation/run", null);
        var r2 = await _client.PostAsync("/api/reconciliation/run", null);

        var result1 = await r1.Content.ReadFromJsonAsync<ReconciliationResultResponse>();
        var result2 = await r2.Content.ReadFromJsonAsync<ReconciliationResultResponse>();

        Assert.NotNull(result1);
        Assert.NotNull(result2);
        Assert.Equal(result1.AccountsMismatched, result2.AccountsMismatched);
        Assert.Equal(result1.AccountsChecked, result2.AccountsChecked);
    }
}
