using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using PokerPlatform.IntegrationTests.Fixtures;

namespace PokerPlatform.IntegrationTests.Auth;

[Collection("Integration")]
public sealed class AuthIntegrationTests(IntegrationTestFixture fix) : IClassFixture<IntegrationTestFixture>
{
    // AI-01: Full register → login → refresh cycle
    [Fact]
    public async Task Register_Login_Refresh_FullCycle()
    {
        var email = $"ai01_{Guid.NewGuid():N}@test.com";

        // Register
        var regResp = await fix.AuthClient.PostAsJsonAsync("/api/auth/register",
            new { username = "user_ai01", email, password = "Password1!", displayName = "AI-01 User" });
        Assert.Equal(HttpStatusCode.OK, regResp.StatusCode);
        var reg = await regResp.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotEmpty(reg!.AccessToken);
        Assert.NotEmpty(reg.RefreshToken);

        // Login
        var loginResp = await fix.AuthClient.PostAsJsonAsync("/api/auth/login",
            new { email, password = "Password1!" });
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        var login = await loginResp.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotEmpty(login!.AccessToken);

        // Refresh
        var refreshResp = await fix.AuthClient.PostAsJsonAsync("/api/auth/refresh",
            new { refreshToken = login.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, refreshResp.StatusCode);
        var refreshed = await refreshResp.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotEqual(login.RefreshToken, refreshed!.RefreshToken); // new token issued
    }

    // AI-02: Duplicate username rejected
    [Fact]
    public async Task Register_DuplicateUsername_ReturnsBadRequest()
    {
        var username = $"dup_{Guid.NewGuid():N}";
        await fix.AuthClient.PostAsJsonAsync("/api/auth/register",
            new { username, email = $"{username}1@test.com", password = "Password1!", displayName = "First" });
        var resp = await fix.AuthClient.PostAsJsonAsync("/api/auth/register",
            new { username, email = $"{username}2@test.com", password = "Password1!", displayName = "Second" });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    // AI-03: Expired/invalid access token rejected on protected endpoint
    [Fact]
    public async Task ExpiredToken_Rejected_On_ProtectedEndpoint()
    {
        fix.AuthClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", "clearly.invalid.token");
        var resp = await fix.AuthClient.GetAsync("/api/players/me");
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        fix.AuthClient.DefaultRequestHeaders.Authorization = null;
    }

    // AI-04: Revoked refresh token cannot be reused
    [Fact]
    public async Task RefreshToken_IsRevoked_OnUse()
    {
        var email = $"ai04_{Guid.NewGuid():N}@test.com";
        var regResp = await fix.AuthClient.PostAsJsonAsync("/api/auth/register",
            new { username = $"user_{Guid.NewGuid():N}", email, password = "Password1!", displayName = "AI04" });
        var reg = await regResp.Content.ReadFromJsonAsync<AuthResponse>();

        // First use: should succeed
        await fix.AuthClient.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = reg!.RefreshToken });

        // Second use of same token: should fail
        var resp2 = await fix.AuthClient.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = reg.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, resp2.StatusCode);
    }

    private record AuthResponse(string AccessToken, string RefreshToken, Guid UserId, string DisplayName);
}
