using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using PokerPlatform.Player.API.Data;

namespace PokerPlatform.Player.API.Controllers;

[ApiController]
[Route("api/players")]
[Authorize]
public sealed class PlayerController(PlayerDbContext db) : ControllerBase
{
    private Guid CurrentUserId =>
        Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);

    [HttpGet("me")]
    public async Task<IActionResult> GetMe()
    {
        var id = CurrentUserId;
        var player = await db.Players.Include(p => p.Stats).FirstOrDefaultAsync(p => p.Id == id);
        if (player is null)
        {
            // Auto-create on first visit using claims from the JWT
            var displayName = User.FindFirst("display_name")?.Value
                           ?? User.FindFirst(ClaimTypes.Name)?.Value
                           ?? "Player";
            player = new PlayerEntity { Id = id, Username = id.ToString(), DisplayName = displayName };
            db.Players.Add(player);
            await db.SaveChangesAsync();
        }
        return Ok(new { player.Id, player.DisplayName, player.AvatarUrl, player.CountryCode, player.CreatedAt, Stats = player.Stats });
    }

    [HttpPut("me")]
    public async Task<IActionResult> UpdateMe([FromBody] UpdatePlayerRequest req)
    {
        var player = await db.Players.FirstOrDefaultAsync(p => p.Id == CurrentUserId);
        if (player is null) return NotFound();

        if (req.DisplayName is not null) player.DisplayName = req.DisplayName;
        if (req.AvatarUrl   is not null) player.AvatarUrl   = req.AvatarUrl;
        if (req.CountryCode is not null) player.CountryCode = req.CountryCode;
        await db.SaveChangesAsync();
        return Ok(player);
    }

    [HttpGet("{id}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetPlayer(Guid id)
    {
        var player = await db.Players.Include(p => p.Stats)
            .FirstOrDefaultAsync(p => p.Id == id);
        return player is null ? NotFound() : Ok(new
        {
            player.Id, player.DisplayName, player.AvatarUrl, player.CountryCode,
            Stats = player.Stats
        });
    }

    [HttpGet("{id}/stats")]
    [AllowAnonymous]
    public async Task<IActionResult> GetStats(Guid id)
    {
        var stats = await db.PlayerStats.FirstOrDefaultAsync(s => s.PlayerId == id);
        return stats is null ? NotFound() : Ok(stats);
    }

    // Called internally to sync user accounts into the player profile DB
    [AllowAnonymous]
    [HttpPost("internal/upsert")]
    public async Task<IActionResult> UpsertPlayer([FromBody] UpsertPlayerRequest req)
    {
        var player = await db.Players.FirstOrDefaultAsync(p => p.Id == req.Id);
        if (player is null)
        {
            db.Players.Add(new PlayerEntity { Id = req.Id, Username = req.Username, DisplayName = req.DisplayName });
        }
        await db.SaveChangesAsync();
        return Ok();
    }
}

public sealed record UpdatePlayerRequest(string? DisplayName, string? AvatarUrl, string? CountryCode);
public sealed record UpsertPlayerRequest(Guid Id, string Username, string DisplayName);
