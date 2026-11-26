using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using PokerPlatform.Domain.Enums;
using PokerPlatform.GameEngine.Core.Engine;

namespace PokerPlatform.GameEngine.API.Hubs;

[Authorize]
public sealed class TableHub : Hub
{
    public async Task JoinTable(string tableId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, $"table:{tableId}");
        await Groups.AddToGroupAsync(Context.ConnectionId, $"spectators:{tableId}");
    }

    public async Task JoinAsSpectator(string tableId)
    {
        // Spectators receive all broadcast events but never ActionRequired hole cards
        await Groups.AddToGroupAsync(Context.ConnectionId, $"spectators:{tableId}");
        await Clients.Caller.SendAsync("SpectatorJoined", new { TableId = tableId });
    }

    public async Task LeaveTable(string tableId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"table:{tableId}");
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"spectators:{tableId}");
    }

    // Client sends action; GameActionController handles REST POST which then notifies via hub
    public Task PostAction(string tableId, ActionType action, long amount) =>
        Clients.Caller.SendAsync("ActionAck", new { Status = "received" });
}

public sealed class LobbyHub : Hub
{
    public Task JoinLobby() => Groups.AddToGroupAsync(Context.ConnectionId, "lobby");
    public Task LeaveLobby() => Groups.RemoveFromGroupAsync(Context.ConnectionId, "lobby");
}
