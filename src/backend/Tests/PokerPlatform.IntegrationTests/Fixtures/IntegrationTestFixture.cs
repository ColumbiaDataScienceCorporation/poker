using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;
using PokerPlatform.Auth.API.Data;

namespace PokerPlatform.IntegrationTests.Fixtures;

// Shared fixture: spins up real PostgreSQL + Redis via Docker, creates WebApplicationFactories
// for each service, and migrates databases. All integration test classes share this fixture.
public sealed class IntegrationTestFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _pg   = new PostgreSqlBuilder()
        .WithImage("postgres:17-alpine")
        .WithDatabase("poker_test")
        .WithUsername("poker")
        .WithPassword("test_pass")
        .Build();

    private readonly RedisContainer _redis = new RedisBuilder()
        .WithImage("redis:7-alpine")
        .Build();

    public string PostgresConnectionString { get; private set; } = string.Empty;
    public string RedisConnectionString    { get; private set; } = string.Empty;

    public WebApplicationFactory<PokerPlatform.Auth.API.Data.ApplicationUser>    AuthFactory    { get; private set; } = null!;
    public WebApplicationFactory<PokerPlatform.Lobby.API.Data.TableEntity>       LobbyFactory   { get; private set; } = null!;
    public WebApplicationFactory<PokerPlatform.Payment.API.Data.AccountEntity>   PaymentFactory { get; private set; } = null!;

    public HttpClient AuthClient    { get; private set; } = null!;
    public HttpClient LobbyClient   { get; private set; } = null!;
    public HttpClient PaymentClient { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_pg.StartAsync(), _redis.StartAsync());

        PostgresConnectionString = _pg.GetConnectionString();
        RedisConnectionString    = _redis.GetConnectionString();

        AuthFactory = new WebApplicationFactory<PokerPlatform.Auth.API.Data.ApplicationUser>()
            .WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                // Replace the production DB context with the test container connection
                var descriptor = services.SingleOrDefault(
                    d => d.ServiceType == typeof(DbContextOptions<AuthDbContext>));
                if (descriptor != null) services.Remove(descriptor);

                services.AddDbContext<AuthDbContext>(opts =>
                    opts.UseNpgsql(PostgresConnectionString + ";Database=poker_auth_test"));
            }));

        LobbyFactory = new WebApplicationFactory<PokerPlatform.Lobby.API.Data.TableEntity>()
            .WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                var descriptor = services.SingleOrDefault(
                    d => d.ServiceType == typeof(DbContextOptions<PokerPlatform.Lobby.API.Data.LobbyDbContext>));
                if (descriptor != null) services.Remove(descriptor);
                services.AddDbContext<PokerPlatform.Lobby.API.Data.LobbyDbContext>(opts =>
                    opts.UseNpgsql(PostgresConnectionString + ";Database=poker_lobby_test"));
            }));

        PaymentFactory = new WebApplicationFactory<PokerPlatform.Payment.API.Data.AccountEntity>()
            .WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                var descriptor = services.SingleOrDefault(
                    d => d.ServiceType == typeof(DbContextOptions<PokerPlatform.Payment.API.Data.PaymentDbContext>));
                if (descriptor != null) services.Remove(descriptor);
                services.AddDbContext<PokerPlatform.Payment.API.Data.PaymentDbContext>(opts =>
                    opts.UseNpgsql(PostgresConnectionString + ";Database=poker_payment_test"));
            }));

        AuthClient    = AuthFactory.CreateClient();
        LobbyClient   = LobbyFactory.CreateClient();
        PaymentClient = PaymentFactory.CreateClient();

        // Run migrations
        using var authScope = AuthFactory.Services.CreateScope();
        await authScope.ServiceProvider.GetRequiredService<AuthDbContext>().Database.MigrateAsync();

        using var lobbyScope = LobbyFactory.Services.CreateScope();
        await lobbyScope.ServiceProvider.GetRequiredService<PokerPlatform.Lobby.API.Data.LobbyDbContext>().Database.MigrateAsync();

        using var payScope = PaymentFactory.Services.CreateScope();
        await payScope.ServiceProvider.GetRequiredService<PokerPlatform.Payment.API.Data.PaymentDbContext>().Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        AuthClient.Dispose();
        LobbyClient.Dispose();
        PaymentClient.Dispose();
        await AuthFactory.DisposeAsync();
        await LobbyFactory.DisposeAsync();
        await PaymentFactory.DisposeAsync();
        await _pg.DisposeAsync();
        await _redis.DisposeAsync();
    }
}

// Helper to retrieve a typed token from the fixture
public static class FixtureHelpers
{
    public static async Task<string> RegisterAndLoginAsync(HttpClient client,
        string email, string password = "Password1!", string displayName = "TestUser")
    {
        var username = email.Split('@')[0] + Guid.NewGuid().ToString("N")[..6];
        await client.PostAsJsonAsync("/api/auth/register",
            new { username, email, password, displayName });
        var resp = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadFromJsonAsync<TokenResponse>();
        return body!.AccessToken;
    }

    private record TokenResponse(string AccessToken, string RefreshToken, Guid UserId, string DisplayName);
}
