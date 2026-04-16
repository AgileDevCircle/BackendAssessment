using System.Net;
using System.Net.Http.Headers;
using BackendAssessment.Tests.Helpers;

namespace BackendAssessment.Tests.Integration;

public sealed class AuthAuthorizationTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly HttpClient _client;

    public AuthAuthorizationTests(TestWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetAccounts_WithoutToken_ReturnsUnauthorized()
    {
        var response = await _client.GetAsync("/api/accounts");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_WithSeededAdminCredentials_ReturnsOk()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "admin",
            password = "Admin123!"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task DeleteAccount_AsManager_ReturnsForbidden()
    {
        var token = await TestAuthHelper.LoginAndGetTokenAsync(_client, "manager", "Manager123!");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.DeleteAsync("/api/accounts/1");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
