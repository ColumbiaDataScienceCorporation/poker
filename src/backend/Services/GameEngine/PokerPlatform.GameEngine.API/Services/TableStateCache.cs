using System.Collections.Concurrent;
using System.Text.Json;

namespace PokerPlatform.GameEngine.API.Services;

// Stores the latest broadcasted state per table so late-joining clients get a snapshot
public sealed class TableStateCache
{
    private readonly ConcurrentDictionary<Guid, TableSnapshot> _snapshots = new();

    public void Update(Guid tableId, string eventName, JsonElement payload)
    {
        _snapshots.AddOrUpdate(tableId,
            _ => Apply(new TableSnapshot(), eventName, payload),
            (_, existing) => Apply(existing, eventName, payload));
    }

    public TableSnapshot? Get(Guid tableId) =>
        _snapshots.TryGetValue(tableId, out var s) ? s : null;

    private static TableSnapshot Apply(TableSnapshot s, string eventName, JsonElement payload)
    {
        switch (eventName)
        {
            case "GameStarted":
                // Rebuild seat map from the authoritative seat list in the payload
                var gsSeats = new Dictionary<int, JsonElement>();
                if (payload.TryGetProperty("seats", out var seatsArr))
                    foreach (var seat in seatsArr.EnumerateArray())
                        if (seat.TryGetProperty("seatNumber", out var sn))
                            gsSeats[sn.GetInt32()] = seat;
                return s with { GameStarted = payload, StreetAdvanced = null, ActionRequired = null, Seats = gsSeats };
            case "PlayerJoined":
                var pjSeats = new Dictionary<int, JsonElement>(s.Seats);
                if (payload.TryGetProperty("seatNumber", out var pjSn))
                    pjSeats[pjSn.GetInt32()] = payload;
                return s with { Seats = pjSeats };
            case "PlayerLeft":
                var plSeats = new Dictionary<int, JsonElement>(s.Seats);
                if (payload.TryGetProperty("seatNumber", out var plSn))
                    plSeats.Remove(plSn.GetInt32());
                return s with { Seats = plSeats };
            case "StreetAdvanced":
                return s with { StreetAdvanced = payload, ActionRequired = null };
            case "ActionRequired":
                return s with { ActionRequired = payload };
            case "PlayerActed":
                return s with { ActionRequired = null };
            case "HandComplete":
                return s with { GameStarted = null, StreetAdvanced = null, ActionRequired = null };
            default:
                return s;
        }
    }
}

public sealed record TableSnapshot
{
    public JsonElement?                  GameStarted    { get; init; }
    public JsonElement?                  StreetAdvanced { get; init; }
    public JsonElement?                  ActionRequired { get; init; }
    public long                          Pot            { get; init; }
    public Dictionary<int, JsonElement>  Seats          { get; init; } = new();
}
