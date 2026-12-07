using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PokerPlatform.Domain.Enums;
using PokerPlatform.GameEngine.Core.Engine;
using PokerPlatform.GameEngine.Core.Models;
using PokerPlatform.Infrastructure.Redis;
using PokerPlatform.Simulation.Worker.Bots;

namespace PokerPlatform.Simulation.Worker.Orchestration;

public sealed record SimulationConfig(
    int    TableCount,
    int    BotsPerTable,
    double SpeedMultiplier  = 1.0,
    SimulationMode Mode     = SimulationMode.SteadyState,
    bool   FullDayMode      = false,
    int    FullDayHours     = 24,
    bool   PlayMode         = false   // play mode: skip global tables, only practice tables
);

public sealed record SimulationMetrics(
    int    ActiveTables,
    int    ActiveBots,
    long   HandsCompleted,
    double HandsPerMinute,
    double AvgActionLatencyMs,
    bool   IsPlayMode = false
);

public sealed class SimulationOrchestrator(ILogger<SimulationOrchestrator> logger, IHttpClientFactory httpFactory,
    IConfiguration config, LobbyBridge? lobbyBridge = null, RedisLeaderboard? leaderboard = null) : IDisposable
{
    private readonly string _gameEngineUrl = config["ServiceUrls:GameEngine"] ?? "http://localhost:5002";
    private readonly string _lobbyUrl       = config["ServiceUrls:Lobby"]      ?? "http://localhost:5003";
    // Serializer options matching the Game Engine SignalR wire format
    private static readonly JsonSerializerOptions _relayJson = new()
    {
        Converters = { new JsonStringEnumConverter() },
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
    private readonly ConcurrentDictionary<Guid, (GameStateMachine Machine, List<BotPlayer> Bots)> _tables = new();
    private readonly ConcurrentBag<double> _actionLatencies = [];
    private long   _handsCompleted;
    private bool   _running;
    private bool   _isPlayMode;
    private SimulationConfig? _config;
    private DateTime _startedAt;
    private CancellationTokenSource _cts = new();
    // Fallback direct Redis connection when DI injection of leaderboard fails
    private RedisLeaderboard? _leaderboard = leaderboard;

    public SimulationMetrics GetMetrics()
    {
        double elapsed = (DateTime.UtcNow - _startedAt).TotalMinutes;
        double hpm     = elapsed > 0 ? _handsCompleted / elapsed : 0;
        double avgLatency = _actionLatencies.Count > 0 ? _actionLatencies.Average() : 0;
        return new SimulationMetrics(_tables.Count, _tables.Values.Sum(t => t.Bots.Count),
            _handsCompleted, hpm, avgLatency, _isPlayMode);
    }

    public async Task StartAsync(SimulationConfig config, CancellationToken ct = default)
    {
        if (_running) throw new InvalidOperationException("Simulation already running.");
        _config    = config;
        _running   = true;
        _isPlayMode = config.PlayMode;
        _startedAt = DateTime.UtcNow;
        _cts       = new CancellationTokenSource(); // must NOT link to the HTTP request token

        logger.LogInformation("Starting simulation: {TableCount} tables, {BotsPerTable} bots, {Mode}, PlayMode={PlayMode}",
            config.TableCount, config.BotsPerTable, config.Mode, config.PlayMode);

        if (config.PlayMode)
        {
            logger.LogInformation("Play mode: global tables skipped — only practice tables will run");
            return;
        }

        // Ensure Redis leaderboard is available — connect directly if DI didn't inject it
        if (_leaderboard is null)
        {
            try
            {
                var mux = StackExchange.Redis.ConnectionMultiplexer.Connect("localhost:6379");
                _leaderboard = new RedisLeaderboard(mux);
                logger.LogInformation("Leaderboard: connected to Redis directly");
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Leaderboard: Redis connection failed — rankings won't be tracked");
            }
        }
        else
        {
            logger.LogInformation("Leaderboard: using injected RedisLeaderboard");
        }

        // Try to connect bots to live lobby tables first
        if (lobbyBridge is not null)
        {
            var lobbyTables = await lobbyBridge.SetupTablesAsync(config.TableCount, config.BotsPerTable, ct);
            if (lobbyTables.Count > 0)
            {
                foreach (var (tableId, bigBlind, buyIn, lobbyBots) in lobbyTables)
                    SpawnTable(config, tableId, bigBlind, buyIn, lobbyBots);
                return;
            }
        }

        // Fallback: standalone in-memory tables (not visible in lobby)
        int targetTables = config.Mode == SimulationMode.Warmup ? 1 : config.TableCount;
        for (int i = 0; i < targetTables && !_cts.Token.IsCancellationRequested; i++)
        {
            SpawnTable(config);
            if (config.Mode == SimulationMode.Warmup)
                await Task.Delay((int)(5000 / config.SpeedMultiplier), _cts.Token);
        }
    }

    public async Task StopAsync()
    {
        _running = false;
        _isPlayMode = false;
        _cts.Cancel();
        // Clear game engine snapshot cache for every active table before clearing tables
        var tableIds = _tables.Keys.ToList();
        _tables.Clear();
        var clearTasks = tableIds.Select(id =>
            httpFactory.CreateClient().DeleteAsync($"{_gameEngineUrl}/api/games/internal/{id}/state")
                .ContinueWith(_ => { }));
        await Task.WhenAll(clearTasks);
        // Await seat clear so Start() sees empty seats immediately after this returns
        try { await httpFactory.CreateClient().DeleteAsync($"{_lobbyUrl}/api/lobby/internal/bot-seats"); }
        catch { /* best-effort */ }
    }

    // Synchronous wrapper kept for internal callers
    public void Stop() => _ = StopAsync();

    // Spawn bots for a single practice table created by a user
    public async Task StartPracticeTableAsync(Guid tableId, long bigBlind, long buyIn, int botCount, double speedMultiplier = 5.0)
    {
        if (!_running)
        {
            _running   = true;
            _isPlayMode = true;
            _startedAt = DateTime.UtcNow;
            _cts       = new CancellationTokenSource();
            if (_leaderboard is null)
                try { var mux = StackExchange.Redis.ConnectionMultiplexer.Connect("localhost:6379"); _leaderboard = new RedisLeaderboard(mux); } catch { }
        }
        if (_tables.ContainsKey(tableId)) return; // already running
        var practiceConfig = new SimulationConfig(TableCount: 1, BotsPerTable: botCount,
            SpeedMultiplier: speedMultiplier, PlayMode: true);
        // Bots get random IDs for practice tables (not tied to lobby accounts)
        var bots = Enumerable.Range(0, botCount).Select(i => {
            var profile = BotProfiles.FromEnum((BotProfile)(i % 5));
            return new BotPlayer(profile, Guid.NewGuid()) { DisplayNameOverride = $"Bot{i + 1}" };
        }).ToList();
        // Lobby creates seats 1..N; seats 1-3 are reserved for humans, so bots start at seat 4
        var seats = bots.Select((b, i) => new SeatState
        {
            SeatNumber = i + 4, PlayerId = b.PlayerId,
            DisplayName = b.DisplayNameOverride!, Stack = buyIn
        }).ToList();
        long sb = bigBlind / 2;
        var machine = new GameStateMachine(tableId, seats, sb, bigBlind,
            actionTimeout: TimeSpan.FromSeconds(30)); // human timeout always 30s; bot speed is controlled via speedMultiplier in DecideActionAsync
        machine.OnEvent += e =>
        {
            if (e.Type == GameEventType.ActionRequired && e.Payload is ActionRequiredPayload ar)
                _ = ProcessBotActionAsync(tableId, ar, practiceConfig.SpeedMultiplier);
            if (e.Type == GameEventType.HandComplete && e.Payload is HandCompletePayload hcp)
            {
                Interlocked.Increment(ref _handsCompleted);
                if (_leaderboard is not null) _ = UpdateLeaderboardAsync(hcp);
            }
            _ = RelayEventAsync(tableId, e);
        };
        _tables[tableId] = (machine, bots);
        // Notify the game engine so the TableStateCache has the bots before the user even connects
        _ = Task.Run(async () =>
        {
            foreach (var seat in seats)
            {
                var body = JsonSerializer.Serialize(
                    new { seatNumber = seat.SeatNumber, playerId = seat.PlayerId, displayName = seat.DisplayName, stack = seat.Stack },
                    _relayJson);
                try { await httpFactory.CreateClient().PostAsync($"{_gameEngineUrl}/api/games/internal/{tableId}/event?eventName=PlayerJoined",
                    new StringContent(body, Encoding.UTF8, "application/json")); } catch { }
            }
        });
        // Delay first hand so the user has time to navigate to the table and connect to SignalR
        _ = Task.Run(async () => { await Task.Delay(6000, _cts.Token); _ = RunTableLoopAsync(tableId, practiceConfig); });
        logger.LogInformation("Practice table {TableId} started with {BotCount} bots (first hand in 6s)", tableId, botCount);
    }

    public ActionResult ApplyHumanAction(Guid tableId, Guid playerId, PokerPlatform.Domain.Enums.ActionType action, long amount)
    {
        if (!_tables.TryGetValue(tableId, out var entry)) return ActionResult.InvalidAction;
        return entry.Machine.ApplyAction(playerId, action, amount);
    }

    // Remove a single table's game machine (practice table cleaned up when creator leaves)
    public void StopTable(Guid tableId) =>
        _tables.TryRemove(tableId, out _);

    // Call LeaveSeat on the game machine so a mid-hand departure triggers sitting-out / auto-fold
    public void RemovePlayer(Guid tableId, Guid playerId)
    {
        if (_tables.TryGetValue(tableId, out var entry))
            entry.Machine.LeaveSeat(playerId);
    }

    private void SpawnTable(SimulationConfig config)
        => SpawnTable(config, Guid.NewGuid(), 100, 10000_00, []);

    private void SpawnTable(SimulationConfig config, Guid tableId, long bigBlind, long buyIn,
        IReadOnlyList<(Guid Id, string Name, int SeatNumber)> lobbyBotIds)
    {
        // Only create as many bots as actually joined the lobby; ghost bots with random GUIDs
        // would be invisible to the lobby (showing e.g. 5/6) while the machine runs 6.
        int actualBotCount = lobbyBotIds.Count > 0 ? lobbyBotIds.Count : config.BotsPerTable;
        var bots = Enumerable.Range(0, actualBotCount)
            .Select(i =>
            {
                var profile  = BotProfiles.FromEnum((BotProfile)(i % 5));
                var playerId = i < lobbyBotIds.Count ? lobbyBotIds[i].Id : Guid.NewGuid();
                var name     = i < lobbyBotIds.Count ? lobbyBotIds[i].Name : profile.Name + i;
                return new BotPlayer(profile, playerId) { DisplayNameOverride = name };
            }).ToList();

        var seats = bots.Select((b, i) => new SeatState
        {
            // Use the actual lobby seat number so GameStarted seatNumbers match PlayerJoined seatNumbers
            SeatNumber  = i < lobbyBotIds.Count ? lobbyBotIds[i].SeatNumber : i + 1,
            PlayerId    = b.PlayerId,
            DisplayName = b.DisplayNameOverride ?? b.Profile.Name + i,
            Stack       = buyIn
        }).ToList();

        long smallBlind = bigBlind / 2;
        var machine = new GameStateMachine(tableId, seats, smallBlind, bigBlind,
            actionTimeout: TimeSpan.FromMilliseconds(30000 / config.SpeedMultiplier));

        machine.OnEvent += e =>
        {
            if (e.Type == GameEventType.ActionRequired && e.Payload is ActionRequiredPayload ar)
                _ = ProcessBotActionAsync(tableId, ar, config.SpeedMultiplier);
            if (e.Type == GameEventType.HandComplete && e.Payload is HandCompletePayload hcp)
            {
                Interlocked.Increment(ref _handsCompleted);
                if (_leaderboard is not null)
                    _ = UpdateLeaderboardAsync(hcp);
                else if (_handsCompleted % 50 == 0)
                    logger.LogWarning("Leaderboard is NULL after {Hands} hands — Redis not injected", _handsCompleted);
            }
            // Relay to Game Engine SignalR hub so the frontend receives live events
            _ = RelayEventAsync(tableId, e);
        };

        _tables[tableId] = (machine, bots);

        // Start hands in a background task
        _ = RunTableLoopAsync(tableId, config);
    }

    private async Task RunTableLoopAsync(Guid tableId, SimulationConfig config)
    {
        int handCount = 0;
        while (_running && !_cts.Token.IsCancellationRequested && _tables.ContainsKey(tableId))
        {
            try
            {
                var (machine, bots) = _tables[tableId];

                // Rebuy any bust bots — clear IsAllIn too since StartHand hasn't run yet to reset it
                foreach (var seat in machine.AllSeatsSnapshot())
                    if (seat.Stack == 0)
                    {
                        seat.Stack   = config.BotsPerTable * 1000_00;
                        seat.IsAllIn = false;
                    }

                // Sync human players who joined or left the lobby seat between hands
                if (lobbyBridge is not null)
                {
                    var botIds  = new HashSet<Guid>(bots.Select(b => b.PlayerId));
                    var humans  = await lobbyBridge.GetHumanSeatsAsync(tableId, botIds, _cts.Token);
                    // All seats: include sitting-out humans so we can fully remove them now that the hand is done
                    var inGame  = machine.AllSeatsSnapshot()
                        .Where(s => !botIds.Contains(s.PlayerId))
                        .Select(s => s.PlayerId).ToHashSet();
                    foreach (var h in humans)
                    {
                        if (!inGame.Contains(h.PlayerId))
                            machine.JoinSeat(new SeatState { SeatNumber = h.SeatNumber, PlayerId = h.PlayerId, DisplayName = h.DisplayName, Stack = h.Stack });
                        else
                        {
                            // Player is still in the machine (possibly sitting-out from a mid-hand leave) — re-activate
                            machine.JoinSeat(new SeatState { SeatNumber = h.SeatNumber, PlayerId = h.PlayerId, DisplayName = h.DisplayName, Stack = h.Stack });
                        }
                    }
                    foreach (var pid in inGame)
                        if (!humans.Any(h => h.PlayerId == pid))
                            machine.LeaveSeat(pid); // fully removes now that status is Complete
                }

                // Wait quietly if fewer than 2 active players — no hand can start yet
                var activePlayers = machine.ActiveSeatsSnapshot()
                    .Where(s => !s.IsSittingOut && s.Stack > 0).ToList();
                if (activePlayers.Count < 2)
                {
                    await Task.Delay(5000, _cts.Token);
                    continue;
                }

                // Rotate dealer through all seats so humans get the button too
                int totalSeats = machine.AllSeatsSnapshot().Count;
                machine.StartHand(handCount % Math.Max(1, totalSeats));
                handCount++;

                bool hasHumans = machine.ActiveSeatsSnapshot().Any(s => !bots.Any(b => b.PlayerId == s.PlayerId));
                // No deadline for any table — hand completes naturally when everyone acts.
                // _cts cancellation is the only forced exit.
                _ = hasHumans; // suppress unused warning; variable kept for inter-hand logic below
                while (machine.Status != Domain.Enums.GameStatus.Complete
                       && !_cts.Token.IsCancellationRequested)
                    await Task.Delay(50, _cts.Token);

                // Inter-hand pause: fixed 10s when humans are watching; scaled for bot-only tables
                int interHandMs = hasHumans ? 10_000 : (int)(10_000 / config.SpeedMultiplier);
                await Task.Delay(interHandMs, _cts.Token);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { logger.LogWarning(ex, "Hand loop error on table {TableId}", tableId); }
        }
    }

    private async Task RelayEventAsync(Guid tableId, GameEvent e)
    {
        // Private hole card relay for human players only
        if (e.Type == GameEventType.HoleCardsDealt && e.Payload is HoleCardsDealtPayload hcd)
        {
            if (!_tables.TryGetValue(tableId, out var t)) return;
            var botIds = t.Bots.Select(b => b.PlayerId).ToHashSet();
            foreach (var (pid, cards) in hcd.HoleCards)
            {
                if (botIds.Contains(pid)) continue; // bots don't need cards sent over SignalR
                var json    = JsonSerializer.Serialize(new { cards }, _relayJson);
                var content = new StringContent(json, Encoding.UTF8, "application/json");
                var url     = $"{_gameEngineUrl}/api/games/internal/{tableId}/event/{pid}?eventName=CardsDealt";
                for (int a = 0; a < 2; a++)
                {
                    try { var r = await httpFactory.CreateClient().PostAsync(url, content); if (r.IsSuccessStatusCode) break; } catch { }
                    if (a == 0) await Task.Delay(150);
                }
            }
            return;
        }

        var (name, payload) = e.Type switch
        {
            GameEventType.GameStarted    when e.Payload is GameStartedPayload    p => ("GameStarted",    (object?)p),
            GameEventType.ActionRequired when e.Payload is ActionRequiredPayload p => ("ActionRequired", (object?)p),
            GameEventType.PlayerActed    when e.Payload is PlayerActedPayload    p => ("PlayerActed",   (object?)p),
            GameEventType.StreetAdvanced when e.Payload is StreetAdvancedPayload p => ("StreetAdvanced", (object?)p),
            GameEventType.HandComplete   when e.Payload is HandCompletePayload   p => ("HandComplete",   (object?)p),
            _ => (null, null)
        };
        if (name is null || payload is null) return;
        // ActionRequired relays with a brief delay so StreetAdvanced/GameStarted (fired just before it
        // in the same synchronous block) always arrives at the browser first, preventing the race where
        // StreetAdvanced clears the ActionRequired that already arrived.
        if (name == "ActionRequired") await Task.Delay(80);
        var body = JsonSerializer.Serialize(payload, _relayJson);
        var dest = $"{_gameEngineUrl}/api/games/internal/{tableId}/event?eventName={name}";
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                var content = new StringContent(body, Encoding.UTF8, "application/json");
                var resp    = await httpFactory.CreateClient().PostAsync(dest, content);
                if (resp.IsSuccessStatusCode) return;
            }
            catch { /* ignore, retry below */ }
            if (attempt == 0) await Task.Delay(150);
        }
    }

    private async Task ProcessBotActionAsync(Guid tableId, ActionRequiredPayload ar, double speed)
    {
        if (!_tables.TryGetValue(tableId, out var entry)) return;
        var bot = entry.Bots.FirstOrDefault(b => b.PlayerId == ar.PlayerId);

        if (bot is null)
        {
            // Human player: wait until their deadline expires, then auto-fold if they haven't acted
            var delay = ar.TimeoutAt - DateTimeOffset.UtcNow;
            if (delay > TimeSpan.Zero)
                try { await Task.Delay(delay, _cts.Token); } catch (OperationCanceledException) { return; }
            if (_tables.TryGetValue(tableId, out var e2))
            {
                var humanSeat = e2.Machine.AllSeatsSnapshot().FirstOrDefault(s => s.PlayerId == ar.PlayerId);
                // Skip if the action deadline has advanced past ar.TimeoutAt — the action moved to a new street
                // and this timer is stale. Without this check, the user gets folded on a later street.
                if (humanSeat is { IsSittingOut: false } &&
                    e2.Machine.CurrentActionDeadline <= ar.TimeoutAt)
                    e2.Machine.ApplyAction(ar.PlayerId, PokerPlatform.Domain.Enums.ActionType.Fold, 0);
            }
            return;
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var (action, amount) = await bot.DecideActionAsync(
            ar.ValidActions, ar.CallAmount, ar.MinRaise, ar.MaxRaise,
            handStrength: Random.Shared.NextDouble(),
            speedMultiplier: speed,
            ct: _cts.Token);
        sw.Stop();
        _actionLatencies.Add(sw.Elapsed.TotalMilliseconds);

        entry.Machine.ApplyAction(ar.PlayerId, action, amount);
    }

    private async Task UpdateLeaderboardAsync(HandCompletePayload hcp)
    {
        try
        {
            foreach (var result in hcp.Results)
            {
                var id = result.PlayerId.ToString();
                await _leaderboard!.IncrementScoreAsync(LeaderboardMetric.HandsPlayed.ToString(), id, 1);
                await _leaderboard!.IncrementScoreAsync(LeaderboardMetric.TotalProfit.ToString(), id, result.NetAmount);
                if (hcp.BigBlind > 0)
                {
                    var hands   = await _leaderboard!.GetScoreAsync(LeaderboardMetric.HandsPlayed.ToString(), id) ?? 1;
                    var prev    = await _leaderboard!.GetScoreAsync(LeaderboardMetric.WinRateBb100.ToString(), id) ?? 0;
                    double bb100 = ((double)result.NetAmount / hcp.BigBlind) * 100.0;
                    double rate  = ((prev * (hands - 1)) + bb100) / hands;
                    await _leaderboard!.UpdateScoreAsync(LeaderboardMetric.WinRateBb100.ToString(), id, rate);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Leaderboard update failed");
        }
    }

    public void Dispose() => _cts.Dispose();
}

// Extension method for GameStateMachine to get active count (for dealer rotation)
internal static class GameStateMachineExtensions
{
    public static int ActiveTableCount(this GameStateMachine _) => 1; // placeholder
}
