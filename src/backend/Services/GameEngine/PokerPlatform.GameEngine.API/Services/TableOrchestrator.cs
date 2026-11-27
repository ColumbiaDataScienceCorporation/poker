using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using PokerPlatform.Domain.Enums;
using PokerPlatform.GameEngine.Core.Engine;
using PokerPlatform.GameEngine.Core.Models;
using PokerPlatform.GameEngine.API.Hubs;
using PokerPlatform.Infrastructure.Redis;

namespace PokerPlatform.GameEngine.API.Services;

// Manages all active GameStateMachines; one per table
public sealed class TableOrchestrator(IHubContext<TableHub> hub, ILogger<TableOrchestrator> logger,
    RedisLeaderboard? leaderboard = null)
{
    private readonly ConcurrentDictionary<Guid, GameStateMachine> _tables = new();
    private readonly ConcurrentDictionary<Guid, int>              _dealerIndex = new();

    public GameStateMachine GetOrCreateTable(Guid tableId, IEnumerable<SeatState> seats, long sb, long bb)
    {
        return _tables.GetOrAdd(tableId, id =>
        {
            var machine = new GameStateMachine(id, seats, sb, bb);
            machine.OnEvent += e => _ = BroadcastEventAsync(e);
            return machine;
        });
    }

    public GameStateMachine? GetTable(Guid tableId) =>
        _tables.TryGetValue(tableId, out var t) ? t : null;

    public void RemoveTable(Guid tableId) => _tables.TryRemove(tableId, out _);

    public int ActiveTableCount => _tables.Count;

    private async Task BroadcastEventAsync(GameEvent e)
    {
        var group = hub.Clients.Group($"table:{e.TableId}");

        switch (e.Type)
        {
            case GameEventType.GameStarted when e.Payload is GameStartedPayload gs:
                await group.SendAsync("GameStarted", gs);
                break;

            case GameEventType.HoleCardsDealt when e.Payload is HoleCardsDealtPayload hc:
                // Send hole cards privately to each player
                foreach (var (playerId, cards) in hc.HoleCards)
                    await hub.Clients.User(playerId.ToString())
                        .SendAsync("CardsDealt", new { Cards = cards });
                break;

            case GameEventType.ActionRequired when e.Payload is ActionRequiredPayload ar:
                await group.SendAsync("ActionRequired", ar);
                break;

            case GameEventType.PlayerActed when e.Payload is PlayerActedPayload pa:
                await group.SendAsync("PlayerActed", pa);
                break;

            case GameEventType.StreetAdvanced when e.Payload is StreetAdvancedPayload sa:
                await group.SendAsync("StreetAdvanced", sa);
                break;

            case GameEventType.HandComplete when e.Payload is HandCompletePayload hcp:
                await group.SendAsync("HandComplete", hcp);
                // Update leaderboard directly in Redis — bypasses Kafka for immediate results
                if (leaderboard is not null)
                    _ = UpdateLeaderboardAsync(hcp, e.TableId);
                break;
        }
    }

    private async Task UpdateLeaderboardAsync(HandCompletePayload hcp, Guid tableId)
    {
        try
        {
            foreach (var result in hcp.Results)
            {
                var id = result.PlayerId.ToString();
                await leaderboard!.IncrementScoreAsync(LeaderboardMetric.HandsPlayed.ToString(), id, 1);
                await leaderboard!.IncrementScoreAsync(LeaderboardMetric.TotalProfit.ToString(), id, result.NetAmount);
                if (hcp.BigBlind > 0)
                {
                    // Running average BB/100 approximation stored as a separate key
                    double bb100 = ((double)result.NetAmount / hcp.BigBlind) * 100.0;
                    var hands = await leaderboard!.GetScoreAsync(LeaderboardMetric.HandsPlayed.ToString(), id) ?? 1;
                    var prev  = await leaderboard!.GetScoreAsync(LeaderboardMetric.WinRateBb100.ToString(), id) ?? 0;
                    double newRate = ((prev * (hands - 1)) + bb100) / hands;
                    await leaderboard!.UpdateScoreAsync(LeaderboardMetric.WinRateBb100.ToString(), id, newRate);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Leaderboard update failed for table {TableId}", tableId);
        }
    }
}
