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

    private static TableSnapshot Apply(TableSnapshot s, string eventName, JsonElement payload) =>
        eventName switch
        {
            "GameStarted"    => s with { GameStarted = payload, StreetAdvanced = null, ActionRequired = null, Pot = 0 },
            "StreetAdvanced" => s with { StreetAdvanced = payload, ActionRequired = null },
            "ActionRequired" => s with { ActionRequired = payload },
            "PlayerActed"    => s with { ActionRequired = null },
            "HandComplete"   => s with { GameStarted = null, ActionRequired = null },
            _ => s
        };
}

public sealed record TableSnapshot
{
    public JsonElement? GameStarted    { get; init; }
    public JsonElement? StreetAdvanced { get; init; }
    public JsonElement? ActionRequired { get; init; }
    public long         Pot            { get; init; }
}
