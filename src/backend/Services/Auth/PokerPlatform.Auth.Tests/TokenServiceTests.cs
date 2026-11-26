using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Moq;
using PokerPlatform.Auth.API.Data;
using PokerPlatform.Auth.API.Services;

namespace PokerPlatform.Auth.Tests;

public class TokenServiceTests
{
    private static IConfiguration BuildConfig() =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"]      = "test-secret-key-must-be-at-least-32-chars-long!!",
            ["Jwt:Issuer"]   = "poker-platform",
            ["Jwt:Audience"] = "poker-platform-clients"
        }).Build();

    private static AuthDbContext BuildDbContext()
    {
        var opts = new DbContextOptionsBuilder<AuthDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AuthDbContext(opts);
    }

    private static (TokenService, AuthDbContext) BuildSut()
    {
        var db      = BuildDbContext();
        var config  = BuildConfig();
        var store   = new UserStore<ApplicationUser, IdentityRole<Guid>, AuthDbContext, Guid>(db);
        var manager = new UserManager<ApplicationUser>(store,
            null, new PasswordHasher<ApplicationUser>(), [], [],
            new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(),
            null, null!);
        return (new TokenService(config, manager, db), db);
    }

    [Fact]
    public async Task GenerateTokens_ReturnsNonEmptyTokens()
    {
        var (sut, db) = BuildSut();
        var user = new ApplicationUser
        {
            Id          = Guid.NewGuid(),
            UserName    = "testuser",
            Email       = "test@example.com",
            DisplayName = "Test User"
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var (access, refresh) = await sut.GenerateTokensAsync(user);

        Assert.NotEmpty(access);
        Assert.NotEmpty(refresh);
    }

    [Fact]
    public async Task AccessToken_ContainsCorrectClaims()
    {
        var (sut, db) = BuildSut();
        var userId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id          = userId,
            UserName    = "claimuser",
            Email       = "claim@example.com",
            DisplayName = "Claim User"
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var (access, _) = await sut.GenerateTokensAsync(user);

        var handler  = new JwtSecurityTokenHandler();
        var key      = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(BuildConfig()["Jwt:Key"]!));
        handler.ValidateToken(access, new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey         = key,
            ValidIssuer              = "poker-platform",
            ValidAudience            = "poker-platform-clients"
        }, out var validToken);

        var jwt = (JwtSecurityToken)validToken;
        Assert.Equal(userId.ToString(), jwt.Subject);
    }

    [Fact]
    public async Task RefreshToken_IsStoredInDatabase()
    {
        var (sut, db) = BuildSut();
        var user = new ApplicationUser
        {
            Id          = Guid.NewGuid(),
            UserName    = "refreshuser",
            Email       = "refresh@example.com",
            DisplayName = "Refresh User"
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var (_, refresh) = await sut.GenerateTokensAsync(user);

        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.Token == refresh);
        Assert.NotNull(stored);
        Assert.Equal(user.Id, stored.UserId);
        Assert.False(stored.IsRevoked);
        Assert.True(stored.ExpiresAt > DateTime.UtcNow);
    }

    [Fact]
    public async Task ValidateRefreshToken_RevokesOnUse()
    {
        var (sut, db) = BuildSut();
        var user = new ApplicationUser
        {
            Id          = Guid.NewGuid(),
            UserName    = "revokeuser",
            Email       = "revoke@example.com",
            DisplayName = "Revoke User"
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var (_, refresh) = await sut.GenerateTokensAsync(user);
        var returned = await sut.ValidateRefreshTokenAsync(refresh);

        Assert.NotNull(returned);
        var stored = await db.RefreshTokens.FirstAsync(t => t.Token == refresh);
        Assert.True(stored.IsRevoked);
    }

    [Fact]
    public async Task ValidateRefreshToken_ReturnsNull_ForExpiredToken()
    {
        var (sut, db) = BuildSut();
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId    = Guid.NewGuid(),
            Token     = "expired-token",
            ExpiresAt = DateTime.UtcNow.AddDays(-1),
            IsRevoked = false
        });
        await db.SaveChangesAsync();

        var result = await sut.ValidateRefreshTokenAsync("expired-token");
        Assert.Null(result);
    }

    [Fact]
    public async Task ValidateRefreshToken_ReturnsNull_ForRevokedToken()
    {
        var (sut, db) = BuildSut();
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId    = Guid.NewGuid(),
            Token     = "revoked-token",
            ExpiresAt = DateTime.UtcNow.AddDays(7),
            IsRevoked = true
        });
        await db.SaveChangesAsync();

        var result = await sut.ValidateRefreshTokenAsync("revoked-token");
        Assert.Null(result);
    }
}
