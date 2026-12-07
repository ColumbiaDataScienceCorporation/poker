using System.Net.Http.Json;
using System.Text.Json;

namespace PokerPlatform.Simulation.Worker.Orchestration;

// Bridges simulation bots into the live lobby: registers bot accounts, joins lobby
// tables, and returns a mapping of lobbyTableId → buyIn for game state machines.
public sealed class LobbyBridge(IHttpClientFactory httpFactory, IConfiguration config, ILogger<LobbyBridge> logger)
{
    private readonly string _authUrl   = config["ServiceUrls:Auth"]   ?? "http://localhost:5001";
    private readonly string _lobbyUrl  = config["ServiceUrls:Lobby"]  ?? "http://localhost:5003";
    private readonly string _playerUrl = config["ServiceUrls:Player"] ?? "http://localhost:5004";

    // Returns list of (tableId, bigBlind, buyIn, botPlayerIds[]) from the lobby, with bots seated.
    public async Task<IReadOnlyList<(Guid TableId, long BigBlind, long BuyIn, List<(Guid Id, string Name, int SeatNumber)> Bots)>> SetupTablesAsync(
        int tableCount, int botsPerTable, CancellationToken ct = default)
    {
        var http = httpFactory.CreateClient();

        // 1. Fetch available lobby tables — skip Practice tables (they manage their own bots)
        var tablesResp = await http.GetFromJsonAsync<List<LobbyTableDto>>(
            $"{_lobbyUrl}/api/lobby/tables?limit=100", ct) ?? [];
        var tables = tablesResp.Where(t => t.TableType != "Practice").Take(tableCount).ToList();

        if (tables.Count == 0)
        {
            logger.LogWarning("No lobby tables found — simulation will run in standalone mode (not visible in lobby)");
            return [];
        }

        logger.LogInformation("Setting up {Count} lobby tables with {Bots} bots each", tables.Count, botsPerTable);

        var result = new List<(Guid, long, long, List<(Guid, string, int)>)>();

        foreach (var table in tables)
        {
            var tableBots = new List<(Guid Id, string Name, int SeatNumber)>();
            // 2. Register + login bots for this table, then seat them
            for (int i = 0; i < botsPerTable; i++)
            {
                var botUsername    = $"Bot_{table.Id.ToString()[..8]}_{i}";  // unique across tables for auth
                var botDisplayName = $"Bot {i + 1}";                         // clean display name
                var (token, userId) = await RegisterAndLoginBotAsync(http, botUsername, ct);
                if (token is null) continue;

                var joinResp = await http.PostAsJsonAsync(
                    $"{_lobbyUrl}/api/lobby/tables/{table.Id}/join",
                    new { buyIn = table.MinBuyIn, displayName = botDisplayName },
                    ct);

                if (joinResp.IsSuccessStatusCode && userId.HasValue)
                {
                    var body = await joinResp.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(ct);
                    int seatNum = body.TryGetProperty("seatNumber", out var sn) ? sn.GetInt32() : i + 1;
                    tableBots.Add((userId.Value, botDisplayName, seatNum));
                }
                else
                    logger.LogDebug("Bot {Name} failed to join table {Id}: {Status}", botDisplayName, table.Id, joinResp.StatusCode);
            }

            result.Add((table.Id, table.BigBlind, table.MaxBuyIn, tableBots));
        }

        return result;
    }

    private async Task<(string? Token, Guid? UserId)> RegisterAndLoginBotAsync(HttpClient http, string name, CancellationToken ct)
    {
        var email = $"{name.ToLower()}@simulation.poker.local";
        // Try register (may already exist — ignore conflict)
        await http.PostAsJsonAsync($"{_authUrl}/api/auth/register",
            new { username = name.ToLower(), email, password = "Sim1234!", displayName = name }, ct);

        var loginResp = await http.PostAsJsonAsync($"{_authUrl}/api/auth/login",
            new { email, password = "Sim1234!" }, ct);
        if (!loginResp.IsSuccessStatusCode) return (null, null);

        var body = await loginResp.Content.ReadFromJsonAsync<JsonElement>(ct);
        body.TryGetProperty("accessToken", out var tok);
        body.TryGetProperty("userId", out var uid);
        var token  = tok.GetString();
        Guid.TryParse(uid.GetString(), out var userId);
        if (token is not null) http.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Sync bot into Player service so leaderboard can resolve display names
        if (userId != Guid.Empty)
            await http.PostAsJsonAsync($"{_playerUrl}/api/players/internal/upsert",
                new { id = userId, username = name.ToLower(), displayName = name }, ct);

        return (token, userId == Guid.Empty ? null : userId);
    }

    // Returns all currently occupied seats for a table (human players only — excludes bots by name prefix)
    public async Task<IReadOnlyList<(Guid PlayerId, string DisplayName, long Stack, int SeatNumber)>> GetHumanSeatsAsync(
        Guid tableId, HashSet<Guid> knownBotIds, CancellationToken ct = default)
    {
        try
        {
            var http  = httpFactory.CreateClient();
            var table = await http.GetFromJsonAsync<JsonElement>($"{_lobbyUrl}/api/lobby/tables/{tableId}", ct);
            if (!table.TryGetProperty("seats", out var seatsEl)) return [];
            var result = new List<(Guid, string, long, int)>();
            foreach (var s in seatsEl.EnumerateArray())
            {
                if (!s.TryGetProperty("playerId", out var pidEl) || pidEl.ValueKind == JsonValueKind.Null) continue;
                if (!Guid.TryParse(pidEl.GetString(), out var pid)) continue;
                if (knownBotIds.Contains(pid)) continue;
                var name   = s.TryGetProperty("displayName", out var n) ? n.GetString() ?? "Player" : "Player";
                var stack  = s.TryGetProperty("stack", out var st) ? st.GetInt64() : 0;
                var seatNo = s.TryGetProperty("seatNumber", out var sn) ? sn.GetInt32() : 0;
                result.Add((pid, name, stack, seatNo));
            }
            return result;
        }
        catch { return []; }
    }

    private record LobbyTableDto(Guid Id, long SmallBlind, long BigBlind, long MinBuyIn, long MaxBuyIn, int MaxSeats, string? TableType = null);
}
