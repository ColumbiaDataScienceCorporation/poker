using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PokerPlatform.Domain.Enums;
using PokerPlatform.Infrastructure.Redis;
using PokerPlatform.Player.API.Data;

namespace PokerPlatform.Player.API.Controllers;

[ApiController]
[Route("api/leaderboard")]
public sealed class LeaderboardController(
    RedisLeaderboard leaderboard,
    PlayerDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetLeaderboard(
        [FromQuery] LeaderboardMetric metric = LeaderboardMetric.WinRateBb100,
        [FromQuery] int limit = 20)
    {
        if (limit is < 1 or > 100) limit = 20;

        var entries = await leaderboard.GetTopAsync(metric.ToString(), limit);
        if (!entries.Any()) return Ok(new { Metric = metric.ToString(), Entries = Array.Empty<object>() });

        // Filter to valid Guids only (skip any test/manual entries)
        var playerIds = entries
            .Where(e => Guid.TryParse(e.MemberId, out _))
            .Select(e => Guid.Parse(e.MemberId)).ToList();
        var players   = await db.Players
            .Where(p => playerIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id);

        var result = entries.Select(e =>
        {
            Guid.TryParse(e.MemberId, out var id);
            players.TryGetValue(id, out var player);
            return new
            {
                Rank        = e.Rank,
                PlayerId    = e.MemberId,
                DisplayName = player?.DisplayName ?? "Unknown",
                AvatarUrl   = player?.AvatarUrl,
                Score       = FormatScore(metric, e.Score),
                RawScore    = e.Score
            };
        });

        return Ok(new { Metric = metric.ToString(), Entries = result });
    }

    [HttpGet("player/{playerId}")]
    public async Task<IActionResult> GetPlayerRanks(Guid playerId)
    {
        var metrics = Enum.GetValues<LeaderboardMetric>();
        var ranks   = new Dictionary<string, object>();

        foreach (var m in metrics)
        {
            var rank  = await leaderboard.GetRankAsync(m.ToString(), playerId.ToString());
            var score = await leaderboard.GetScoreAsync(m.ToString(), playerId.ToString());
            ranks[m.ToString()] = new { Rank = rank < 0 ? (long?)null : rank, Score = score };
        }

        var stats = await db.PlayerStats.FirstOrDefaultAsync(s => s.PlayerId == playerId);
        return Ok(new
        {
            PlayerId     = playerId,
            HandsPlayed  = stats?.TotalHandsPlayed ?? 0,
            WinRateBb100 = stats?.WinRateBb100 ?? 0m,
            Ranks        = ranks
        });
    }

    private static string FormatScore(LeaderboardMetric metric, double score) => metric switch
    {
        LeaderboardMetric.WinRateBb100 => $"{score:F2} BB/100",
        LeaderboardMetric.TotalProfit  => $"${score / 100:N2}",
        LeaderboardMetric.HandsPlayed  => $"{(long)score:N0} hands",
        LeaderboardMetric.Vpip         => $"{score:F1}%",
        _                              => score.ToString("F2")
    };
}
