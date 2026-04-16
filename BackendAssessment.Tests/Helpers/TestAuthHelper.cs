using System.Text.Json;
using BackendAssessment.Dtos;

namespace BackendAssessment.Tests.Helpers;

public static class TestAuthHelper
{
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
}
