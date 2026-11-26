using Microsoft.AspNetCore.Identity;

namespace PokerPlatform.Auth.API.Data;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string   DisplayName { get; set; } = string.Empty;
    public string?  CountryCode { get; set; }
    public DateTime CreatedAt   { get; set; } = DateTime.UtcNow;
    public bool     IsActive    { get; set; } = true;
}
