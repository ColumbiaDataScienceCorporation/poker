using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using PokerPlatform.GameEngine.Core.Engine;
using PokerPlatform.GameEngine.Core.Models;
using PokerPlatform.GameEngine.API.Hubs;

namespace PokerPlatform.GameEngine.API.Services;

// Manages all active GameStateMachines; one per table
public sealed class TableOrchestrator(IHubContext<TableHub> hub, ILogger<TableOrchestrator> logger)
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
                break;
        }
    }
}
