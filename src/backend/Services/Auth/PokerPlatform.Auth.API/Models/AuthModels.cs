using System.ComponentModel.DataAnnotations;

namespace PokerPlatform.Auth.API.Models;

public sealed record RegisterRequest(
    [Required, MinLength(3), MaxLength(50)] string Username,
    [Required, EmailAddress]                string Email,
    [Required, MinLength(8)]                string Password,
    [Required, MinLength(3), MaxLength(50)] string DisplayName,
    [MaxLength(2)]                          string? CountryCode
);

public sealed record LoginRequest(
    [Required] string Email,
    [Required] string Password
);

public sealed record RefreshRequest(
    [Required] string RefreshToken
);

public sealed record AuthResponse(
    string AccessToken,
    string RefreshToken,
    Guid   UserId,
    string DisplayName
);
