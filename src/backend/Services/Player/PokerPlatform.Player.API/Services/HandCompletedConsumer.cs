using System.Text.Json;
using Confluent.Kafka;
using Microsoft.EntityFrameworkCore;
using PokerPlatform.Domain.Enums;
using PokerPlatform.Infrastructure.Redis;
using PokerPlatform.Player.API.Data;

namespace PokerPlatform.Player.API.Services;

// Consumes game.hand.completed Kafka events and updates player stats + leaderboard
public sealed class HandCompletedConsumer(
    IServiceScopeFactory scopeFactory,
    RedisLeaderboard leaderboard,
    IConfiguration config,
    ILogger<HandCompletedConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var bootstrapServers = config["Kafka:BootstrapServers"] ?? "localhost:9092";
        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = bootstrapServers,
            GroupId          = "player-stats-updater",
            AutoOffsetReset  = AutoOffsetReset.Earliest,
            EnableAutoCommit = false
        }).Build();

        consumer.Subscribe("game.hand.completed");
        logger.LogInformation("PlayerStats consumer started on game.hand.completed");

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var result = consumer.Consume(ct);
                var payload = JsonSerializer.Deserialize<HandCompletedPayload>(result.Message.Value);
                if (payload is not null)
                    await ProcessHandAsync(payload, ct);
                consumer.Commit(result);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { logger.LogError(ex, "Error processing hand.completed event"); }
        }

        consumer.Close();
    }

    private async Task ProcessHandAsync(HandCompletedPayload payload, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlayerDbContext>();

        foreach (var result in payload.Results)
        {
            var stats = await db.PlayerStats.FirstOrDefaultAsync(s => s.PlayerId == result.PlayerId, ct);
            if (stats is null)
            {
                stats = new PlayerStatsEntity { PlayerId = result.PlayerId };
                db.PlayerStats.Add(stats);
            }

            stats.TotalHandsPlayed++;
            // Store as BB/100: (net chips / bigBlind) × 100 = BB won per 100 hands
            if (payload.BigBlind > 0)
            {
                decimal bbWon100 = (result.NetAmount / (decimal)payload.BigBlind) * 100m;
                stats.WinRateBb100 = ((stats.WinRateBb100 * (stats.TotalHandsPlayed - 1)) + bbWon100)
                                     / stats.TotalHandsPlayed;
            }
            stats.UpdatedAt = DateTime.UtcNow;

            // Update Redis leaderboard sorted sets
            await leaderboard.IncrementScoreAsync(
                LeaderboardMetric.HandsPlayed.ToString(), result.PlayerId.ToString(), 1);
            await leaderboard.IncrementScoreAsync(
                LeaderboardMetric.TotalProfit.ToString(), result.PlayerId.ToString(), result.NetAmount);
            await leaderboard.UpdateScoreAsync(
                LeaderboardMetric.WinRateBb100.ToString(), result.PlayerId.ToString(),
                (double)stats.WinRateBb100);
        }

        await db.SaveChangesAsync(ct);
    }
}

// Minimal DTO matching the Kafka event payload
internal sealed record HandCompletedPayload(
    Guid TableId,
    long HandNumber,
    long BigBlind,
    IReadOnlyList<HandResultDto> Results
);

internal sealed record HandResultDto(
    Guid PlayerId,
    long NetAmount,
    bool IsWinner
);
