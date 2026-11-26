using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;
using PokerPlatform.Auth.API.Controllers;
using PokerPlatform.Auth.API.Data;
using PokerPlatform.Auth.API.Models;
using PokerPlatform.Auth.API.Services;

namespace PokerPlatform.Auth.Tests;

public class AuthControllerTests
{
    private static IConfiguration BuildConfig() =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"]      = "test-secret-key-must-be-at-least-32-chars-long!!",
            ["Jwt:Issuer"]   = "poker-platform",
            ["Jwt:Audience"] = "poker-platform-clients"
        }).Build();

    private static AuthDbContext BuildDb() =>
        new(new DbContextOptionsBuilder<AuthDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static (AuthController ctrl, UserManager<ApplicationUser> mgr, AuthDbContext db) BuildSut()
    {
        var db      = BuildDb();
        var config  = BuildConfig();
        var store   = new UserStore<ApplicationUser, IdentityRole<Guid>, AuthDbContext, Guid>(db);
        var manager = new UserManager<ApplicationUser>(store,
            Options.Create(new IdentityOptions { User = { RequireUniqueEmail = true } }),
            new PasswordHasher<ApplicationUser>(),
            [new UserValidator<ApplicationUser>()],
            [new PasswordValidator<ApplicationUser>()],
            new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(),
            null, NullLogger<UserManager<ApplicationUser>>.Instance);
        var tokenSvc = new TokenService(config, manager, db);
        var ctrl     = new AuthController(manager, tokenSvc);
        ctrl.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        return (ctrl, manager, db);
    }

    [Fact]
    public async Task Register_ValidUser_Returns200WithTokens()
    {
        var (ctrl, _, _) = BuildSut();
        var req = new RegisterRequest("alice", "alice@example.com", "Password1!", "Alice", "GB");

        var result = await ctrl.Register(req) as OkObjectResult;

        Assert.NotNull(result);
        var response = result.Value as AuthResponse;
        Assert.NotEmpty(response!.AccessToken);
        Assert.NotEmpty(response.RefreshToken);
    }

    [Fact]
    public async Task Register_DuplicateEmail_ReturnsBadRequest()
    {
        var (ctrl, mgr, _) = BuildSut();
        await mgr.CreateAsync(new ApplicationUser
        {
            UserName = "bob", Email = "dup@example.com", DisplayName = "Bob"
        }, "Password1!");

        var result = await ctrl.Register(
            new RegisterRequest("bob2", "dup@example.com", "Password1!", "Bob2", null));

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task Login_ValidCredentials_Returns200()
    {
        var (ctrl, mgr, _) = BuildSut();
        var user = new ApplicationUser { UserName = "eve", Email = "eve@example.com", DisplayName = "Eve" };
        await mgr.CreateAsync(user, "Password1!");

        var result = await ctrl.Login(new LoginRequest("eve@example.com", "Password1!")) as OkObjectResult;

        Assert.NotNull(result);
        Assert.IsType<AuthResponse>(result.Value);
    }

    [Fact]
    public async Task Login_WrongPassword_Returns401()
    {
        var (ctrl, mgr, _) = BuildSut();
        var user = new ApplicationUser { UserName = "frank", Email = "frank@example.com", DisplayName = "Frank" };
        await mgr.CreateAsync(user, "Password1!");

        var result = await ctrl.Login(new LoginRequest("frank@example.com", "WrongPass!"));

        Assert.IsType<UnauthorizedObjectResult>(result);
    }

    [Fact]
    public async Task Login_UnknownEmail_Returns401()
    {
        var (ctrl, _, _) = BuildSut();
        var result = await ctrl.Login(new LoginRequest("nobody@example.com", "Password1!"));
        Assert.IsType<UnauthorizedObjectResult>(result);
    }

    [Fact]
    public async Task Login_InactiveAccount_ReturnsForbid()
    {
        var (ctrl, mgr, db) = BuildSut();
        var user = new ApplicationUser
        {
            UserName = "inactive", Email = "inactive@example.com",
            DisplayName = "Inactive", IsActive = false
        };
        await mgr.CreateAsync(user, "Password1!");

        var result = await ctrl.Login(new LoginRequest("inactive@example.com", "Password1!"));

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Refresh_ValidToken_Returns200WithNewTokens()
    {
        var (ctrl, mgr, _) = BuildSut();
        var loginResult = await ctrl.Register(
            new RegisterRequest("refresh_u", "refresh@example.com", "Password1!", "RefreshUser", null))
            as OkObjectResult;
        var original = (AuthResponse)loginResult!.Value!;

        var result = await ctrl.Refresh(new RefreshRequest(original.RefreshToken)) as OkObjectResult;

        Assert.NotNull(result);
        var refreshed = (AuthResponse)result.Value!;
        Assert.NotEqual(original.RefreshToken, refreshed.RefreshToken);
    }

    [Fact]
    public async Task Refresh_InvalidToken_Returns401()
    {
        var (ctrl, _, _) = BuildSut();
        var result = await ctrl.Refresh(new RefreshRequest("not-a-real-token"));
        Assert.IsType<UnauthorizedObjectResult>(result);
    }
}
