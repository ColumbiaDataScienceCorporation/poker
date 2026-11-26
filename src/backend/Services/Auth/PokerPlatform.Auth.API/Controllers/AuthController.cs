using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using PokerPlatform.Auth.API.Data;
using PokerPlatform.Auth.API.Models;
using PokerPlatform.Auth.API.Services;

namespace PokerPlatform.Auth.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    UserManager<ApplicationUser> userManager,
    TokenService tokenService) : ControllerBase
{
    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest req)
    {
        var user = new ApplicationUser
        {
            UserName    = req.Username,
            Email       = req.Email,
            DisplayName = req.DisplayName,
            CountryCode = req.CountryCode
        };

        var result = await userManager.CreateAsync(user, req.Password);
        if (!result.Succeeded)
            return BadRequest(new { Errors = result.Errors.Select(e => e.Description) });

        var (accessToken, refreshToken) = await tokenService.GenerateTokensAsync(user);
        return Ok(new AuthResponse(accessToken, refreshToken, user.Id, user.DisplayName));
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        var user = await userManager.FindByEmailAsync(req.Email);
        if (user is null || !await userManager.CheckPasswordAsync(user, req.Password))
            return Unauthorized(new { Error = "Invalid credentials." });

        if (!user.IsActive)
            return Forbid();

        var (accessToken, refreshToken) = await tokenService.GenerateTokensAsync(user);
        return Ok(new AuthResponse(accessToken, refreshToken, user.Id, user.DisplayName));
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] RefreshRequest req)
    {
        var user = await tokenService.ValidateRefreshTokenAsync(req.RefreshToken);
        if (user is null)
            return Unauthorized(new { Error = "Invalid or expired refresh token." });

        var (accessToken, refreshToken) = await tokenService.GenerateTokensAsync(user);
        return Ok(new AuthResponse(accessToken, refreshToken, user.Id, user.DisplayName));
    }

    [HttpPost("logout")]
    public IActionResult Logout() => Ok();
}
