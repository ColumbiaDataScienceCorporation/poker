using Microsoft.EntityFrameworkCore;
using PokerPlatform.Domain.Enums;
using PokerPlatform.Player.API.Controllers;
using PokerPlatform.Player.API.Data;

namespace PokerPlatform.Player.Tests;

// ── Helpers ──────────────────────────────────────────────────────────────────

file static class Helpers
{
    public static PlayerDbContext BuildDb() =>
        new(new DbContextOptionsBuilder<PlayerDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    public static PlayerEntity SeedPlayer(PlayerDbContext db, string displayName = "Alice")
    {
        var player = new PlayerEntity { Id = Guid.NewGuid(), Username = displayName.ToLower(), DisplayName = displayName };
        db.Players.Add(player);
        db.SaveChanges();
        return player;
    }

    // Replicates the win-rate calculation from HandCompletedConsumer
    public static async Task ProcessHand(PlayerDbContext db, Guid playerId, long netAmount, long bigBlind = 100)
    {
        var stats = await db.PlayerStats.FirstOrDefaultAsync(s => s.PlayerId == playerId);
        if (stats is null)
        {
            stats = new PlayerStatsEntity { PlayerId = playerId };
            db.PlayerStats.Add(stats);
        }

        stats.TotalHandsPlayed++;
        if (bigBlind > 0)
        {
            // Scale to BB/100: (chips / bigBlind) × 100
            decimal bbWon100 = (netAmount / (decimal)bigBlind) * 100m;
            stats.WinRateBb100 = ((stats.WinRateBb100 * (stats.TotalHandsPlayed - 1)) + bbWon100)
                                 / stats.TotalHandsPlayed;
        }
        stats.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }
}

// ── PlayerController Tests ───────────────────────────────────────────────────

public class PlayerControllerTests
{
    [Fact]
    public async Task GetMe_ReturnsOwnProfile()
    {
        var db     = Helpers.BuildDb();
        var player = Helpers.SeedPlayer(db, "Bob");
        var ctrl   = ControllerHelpers.BuildController<PlayerController>(db, player.Id);

        var result = await ctrl.GetMe() as Microsoft.AspNetCore.Mvc.OkObjectResult;

        Assert.NotNull(result);
        var returned = result.Value as PlayerEntity;
        Assert.Equal("Bob", returned!.DisplayName);
    }

    [Fact]
    public async Task GetPlayer_ReturnsNotFound_ForUnknownId()
    {
        var db   = Helpers.BuildDb();
        var ctrl = ControllerHelpers.BuildController<PlayerController>(db, Guid.NewGuid());

        var result = await ctrl.GetPlayer(Guid.NewGuid());

        Assert.IsType<Microsoft.AspNetCore.Mvc.NotFoundResult>(result);
    }

    [Fact]
    public async Task UpdateMe_ChangesDisplayName()
    {
        var db     = Helpers.BuildDb();
        var player = Helpers.SeedPlayer(db, "OldName");
        var ctrl   = ControllerHelpers.BuildController<PlayerController>(db, player.Id);

        await ctrl.UpdateMe(new UpdatePlayerRequest("NewName", null, null));

        var updated = await db.Players.FindAsync(player.Id);
        Assert.Equal("NewName", updated!.DisplayName);
    }

    [Fact]
    public async Task GetStats_ReturnsNotFound_WhenNoHandsPlayed()
    {
        var db     = Helpers.BuildDb();
        var player = Helpers.SeedPlayer(db);
        var ctrl   = ControllerHelpers.BuildController<PlayerController>(db, player.Id);

        var result = await ctrl.GetStats(player.Id);

        Assert.IsType<Microsoft.AspNetCore.Mvc.NotFoundResult>(result);
    }
}

// ── Ranking / Win Rate Calculation Tests ─────────────────────────────────────

public class PlayerRankingTests
{
    [Fact]
    public async Task WinRate_IsZero_BeforeAnyHands()
    {
        var db     = Helpers.BuildDb();
        var player = Helpers.SeedPlayer(db);

        var stats = await db.PlayerStats.FirstOrDefaultAsync(s => s.PlayerId == player.Id);
        Assert.Null(stats); // no stats row until first hand
    }

    [Fact]
    public async Task WinRate_CorrectlyCalculated_AfterOneHand()
    {
        var db     = Helpers.BuildDb();
        var player = Helpers.SeedPlayer(db);

        // Win 200 chips at a $0.50/$1.00 table (bigBlind=100 cents)
        // Expected BB/100 = (200 / 100) = 2 BB won × (100/1 hands) = 200 BB/100
        await Helpers.ProcessHand(db, player.Id, netAmount: 200, bigBlind: 100);

        var stats = await db.PlayerStats.FirstAsync(s => s.PlayerId == player.Id);
        Assert.Equal(1, stats.TotalHandsPlayed);
        Assert.Equal(200m, stats.WinRateBb100);
    }

    [Fact]
    public async Task WinRate_IsRunningAverage_AcrossMultipleHands()
    {
        var db     = Helpers.BuildDb();
        var player = Helpers.SeedPlayer(db);

        // Hand 1: win 100 chips → +1 BB
        await Helpers.ProcessHand(db, player.Id, netAmount: 100, bigBlind: 100);
        // Hand 2: lose 300 chips → -3 BB
        await Helpers.ProcessHand(db, player.Id, netAmount: -300, bigBlind: 100);

        var stats = await db.PlayerStats.FirstAsync(s => s.PlayerId == player.Id);
        // Average = (1 + (-3)) / 2 = -1 BB per hand = -100 BB/100
        Assert.Equal(2, stats.TotalHandsPlayed);
        Assert.Equal(-100m, stats.WinRateBb100);
    }

    [Fact]
    public async Task HandsPlayed_IncrementsByOnePerHand()
    {
        var db     = Helpers.BuildDb();
        var player = Helpers.SeedPlayer(db);

        for (int i = 0; i < 5; i++)
            await Helpers.ProcessHand(db, player.Id, netAmount: 0, bigBlind: 100);

        var stats = await db.PlayerStats.FirstAsync(s => s.PlayerId == player.Id);
        Assert.Equal(5, stats.TotalHandsPlayed);
    }

    [Fact]
    public async Task WinRate_ZeroBigBlind_DoesNotDivideByZero()
    {
        var db     = Helpers.BuildDb();
        var player = Helpers.SeedPlayer(db);

        // bigBlind=0 must not throw
        var ex = await Record.ExceptionAsync(() =>
            Helpers.ProcessHand(db, player.Id, netAmount: 500, bigBlind: 0));
        Assert.Null(ex);
    }

    [Fact]
    public async Task NetLoss_ProducesNegativeWinRate()
    {
        var db     = Helpers.BuildDb();
        var player = Helpers.SeedPlayer(db);

        // Lose 400 chips at $1/$2 (bigBlind=200)
        await Helpers.ProcessHand(db, player.Id, netAmount: -400, bigBlind: 200);

        var stats = await db.PlayerStats.FirstAsync(s => s.PlayerId == player.Id);
        Assert.True(stats.WinRateBb100 < 0);
    }

    [Fact]
    public async Task WinRate_ConvergesTo_ExpectedValue_Over100Hands()
    {
        var db     = Helpers.BuildDb();
        var player = Helpers.SeedPlayer(db);

        // Always win 50 chips on a 100-chip big blind → +0.5 BB/hand = +50 BB/100
        for (int i = 0; i < 100; i++)
            await Helpers.ProcessHand(db, player.Id, netAmount: 50, bigBlind: 100);

        var stats = await db.PlayerStats.FirstAsync(s => s.PlayerId == player.Id);
        Assert.Equal(100, stats.TotalHandsPlayed);
        // Allow ±1 BB/100 rounding tolerance
        Assert.InRange(stats.WinRateBb100, 49m, 51m);
    }

    [Fact]
    public async Task MultiplePlayersHaveIndependentStats()
    {
        var db  = Helpers.BuildDb();
        var p1  = Helpers.SeedPlayer(db, "PlayerOne");
        var p2  = Helpers.SeedPlayer(db, "PlayerTwo");

        await Helpers.ProcessHand(db, p1.Id, netAmount: 500, bigBlind: 100);
        await Helpers.ProcessHand(db, p2.Id, netAmount: -200, bigBlind: 100);

        var s1 = await db.PlayerStats.FirstAsync(s => s.PlayerId == p1.Id);
        var s2 = await db.PlayerStats.FirstAsync(s => s.PlayerId == p2.Id);

        Assert.True(s1.WinRateBb100 > 0);
        Assert.True(s2.WinRateBb100 < 0);
        Assert.Equal(1, s1.TotalHandsPlayed);
        Assert.Equal(1, s2.TotalHandsPlayed);
    }
}

// ── Leaderboard Format Tests ─────────────────────────────────────────────────

public class LeaderboardFormatTests
{
    [Theory]
    [InlineData(LeaderboardMetric.WinRateBb100, 10.5, "10.50 BB/100")]
    [InlineData(LeaderboardMetric.TotalProfit,  100_00, "$100.00")]
    [InlineData(LeaderboardMetric.HandsPlayed,  1500,  "1,500 hands")]
    public void FormatScore_ProducesCorrectString(LeaderboardMetric metric, double score, string expected)
    {
        // FormatScore is private; test via reflection to verify display logic
        var method = typeof(LeaderboardController)
            .GetMethod("FormatScore", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(method);
        var result = (string?)method!.Invoke(null, [metric, score]);
        Assert.Equal(expected, result);
    }
}

// ── Controller setup helper ───────────────────────────────────────────────────

file static class ControllerHelpers
{
    public static T BuildController<T>(PlayerDbContext db, Guid userId) where T : class
    {
        var claims = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity([
                new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, userId.ToString())
            ], "test"));

        var ctrl = (T)Activator.CreateInstance(typeof(T), db)!;
        // Inject HttpContext with the user principal
        var httpCtx = new Microsoft.AspNetCore.Http.DefaultHttpContext { User = claims };
        ((Microsoft.AspNetCore.Mvc.ControllerBase)(object)ctrl).ControllerContext =
            new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = httpCtx };
        return ctrl;
    }
}
