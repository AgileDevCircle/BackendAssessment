using BackendAssessment.Dtos;
using System.Net.Http.Headers;
using System.Text.Json;

namespace BackendAssessment.Tests.Helpers;

public static class TestAuthHelper
{
    // ── Seeded credentials (must match SeedData.cs) ───────────────────────────
    public const string AdminUser = "admin";
    public const string AdminPassword = "Admin123!";

    public const string ManagerUser = "manager";
    public const string ManagerPassword = "Manager123!";

    public const string AnalystUser = "analyst";
    public const string AnalystPassword = "Analyst123!";

    public static async Task<string> LoginAndGetTokenAsync(HttpClient client, string username, string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = username,
            Password = password
        });

        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(payload);

        return document.RootElement.GetProperty("accessToken").GetString()!;
    }

    // ── Convenience wrappers ──────────────────────────────────────────────────

    /// <summary>
    /// Authenticates with the given credentials and mutates the client's
    /// DefaultRequestHeaders so every subsequent request carries the token.
    /// Returns a disposable scope that clears the header when disposed.
    /// </summary>
    public static async Task<IDisposable> AuthenticateAsync(
        HttpClient client, string username, string password)
    {
        var token = await LoginAndGetTokenAsync(client, username, password);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        // Return a simple disposable that removes the auth header when done,
        // allowing a single HttpClient to be used across multiple role scenarios.
        return new AuthScope(client);
    }

    public static Task<IDisposable> AuthenticateAsAdminAsync(HttpClient client) =>
        AuthenticateAsync(client, AdminUser, AdminPassword);

    public static Task<IDisposable> AuthenticateAsManagerAsync(HttpClient client) =>
        AuthenticateAsync(client, ManagerUser, ManagerPassword);

    public static Task<IDisposable> AuthenticateAsAnalystAsync(HttpClient client) =>
        AuthenticateAsync(client, AnalystUser, AnalystPassword);

    // ── Internal disposable ───────────────────────────────────────────────────

    private sealed class AuthScope(HttpClient client) : IDisposable
    {
        public void Dispose() =>
            client.DefaultRequestHeaders.Authorization = null;
    }
}
