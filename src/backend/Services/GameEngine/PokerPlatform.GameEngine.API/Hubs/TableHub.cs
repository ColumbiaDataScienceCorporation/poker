using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using PokerPlatform.Domain.Enums;
using PokerPlatform.GameEngine.API.Services;
using PokerPlatform.GameEngine.Core.Engine;

namespace PokerPlatform.GameEngine.API.Hubs;

[Authorize]
public sealed class TableHub(TableStateCache cache) : Hub
{
    public async Task JoinTable(string tableId)
    {
        await SendSnapshotAsync(tableId);
        await Groups.AddToGroupAsync(Context.ConnectionId, $"table:{tableId}");
        await Groups.AddToGroupAsync(Context.ConnectionId, $"spectators:{tableId}");
    }

    public async Task JoinAsSpectator(string tableId)
    {
        await SendSnapshotAsync(tableId);
        await Clients.Caller.SendAsync("SpectatorJoined", new { TableId = tableId });
        await Groups.AddToGroupAsync(Context.ConnectionId, $"table:{tableId}");
        await Groups.AddToGroupAsync(Context.ConnectionId, $"spectators:{tableId}");
    }

    public async Task LeaveTable(string tableId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"table:{tableId}");
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"spectators:{tableId}");
    }

    // Sends cached hand state so late-joining clients don't see a blank table
    private async Task SendSnapshotAsync(string tableId)
    {
        if (!Guid.TryParse(tableId, out var id)) return;
        var snap = cache.Get(id);
        if (snap is null) return;
        // Replay current seated players first so the UI shows who is at the table between hands
        foreach (var (_, seat) in snap.Seats)
            await Clients.Caller.SendAsync("PlayerJoined", seat);
        if (snap.GameStarted.HasValue)
            await Clients.Caller.SendAsync("GameStarted", snap.GameStarted.Value);
        if (snap.StreetAdvanced.HasValue)
            await Clients.Caller.SendAsync("StreetAdvanced", snap.StreetAdvanced.Value);
        if (snap.ActionRequired.HasValue)
            await Clients.Caller.SendAsync("ActionRequired", snap.ActionRequired.Value);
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
