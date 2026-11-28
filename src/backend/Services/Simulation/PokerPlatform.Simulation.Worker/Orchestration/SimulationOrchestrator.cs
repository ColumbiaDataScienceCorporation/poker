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
    // FullDay: compresses 24h of play into SpeedMultiplier×realTime
    // e.g. SpeedMultiplier=48 → 24h in 30 minutes; =24 → 24h in 60 minutes
    bool   FullDayMode      = false,
    int    FullDayHours     = 24
);

public sealed record SimulationMetrics(
    int    ActiveTables,
    int    ActiveBots,
    long   HandsCompleted,
    double HandsPerMinute,
    double AvgActionLatencyMs
);

public sealed class SimulationOrchestrator(ILogger<SimulationOrchestrator> logger, IHttpClientFactory httpFactory,
    IConfiguration config, LobbyBridge? lobbyBridge = null, RedisLeaderboard? leaderboard = null) : IDisposable
{
    private readonly string _gameEngineUrl = config["ServiceUrls:GameEngine"] ?? "http://localhost:5002";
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
            _handsCompleted, hpm, avgLatency);
    }

    public async Task StartAsync(SimulationConfig config, CancellationToken ct = default)
    {
        if (_running) throw new InvalidOperationException("Simulation already running.");
        _config    = config;
        _running   = true;
        _startedAt = DateTime.UtcNow;
        _cts       = CancellationTokenSource.CreateLinkedTokenSource(ct);

        logger.LogInformation("Starting simulation: {TableCount} tables, {BotsPerTable} bots, {Mode}",
            config.TableCount, config.BotsPerTable, config.Mode);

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

    public void Stop()
    {
        _running = false;
        _cts.Cancel();
        _tables.Clear();
    }

    private void SpawnTable(SimulationConfig config)
        => SpawnTable(config, Guid.NewGuid(), 100, 10000_00, []);

    private void SpawnTable(SimulationConfig config, Guid tableId, long bigBlind, long buyIn,
        IReadOnlyList<(Guid Id, string Name)> lobbyBotIds)
    {
        // Use real lobby player IDs when available so game engine player IDs match lobby seat IDs
        var bots = Enumerable.Range(0, config.BotsPerTable)
            .Select(i =>
            {
                var profile  = BotProfiles.FromEnum((BotProfile)(i % 5));
                var playerId = i < lobbyBotIds.Count ? lobbyBotIds[i].Id : Guid.NewGuid();
                var name     = i < lobbyBotIds.Count ? lobbyBotIds[i].Name : profile.Name + i;
                return new BotPlayer(profile, playerId) { DisplayNameOverride = name };
            }).ToList();

        var seats = bots.Select((b, i) => new SeatState
        {
            SeatNumber  = i,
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

                // Rebuy any bust bots so the table never stalls with < 2 active players
                foreach (var seat in machine.ActiveSeatsSnapshot())
                    if (seat.Stack == 0 && !seat.IsAllIn)
                        seat.Stack = config.BotsPerTable * 1000_00; // rebuy to 1,000 BB

                machine.StartHand(handCount % Math.Max(1, bots.Count));
                handCount++;

                int timeout = (int)(60_000 / config.SpeedMultiplier);
                var deadline = DateTime.UtcNow.AddMilliseconds(timeout);
                while (machine.Status != Domain.Enums.GameStatus.Complete
                       && DateTime.UtcNow < deadline
                       && !_cts.Token.IsCancellationRequested)
                    await Task.Delay(50, _cts.Token);

                await Task.Delay((int)(2000 / config.SpeedMultiplier), _cts.Token);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { logger.LogWarning(ex, "Hand loop error on table {TableId}", tableId); }
        }
    }

    private async Task RelayEventAsync(Guid tableId, GameEvent e)
    {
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
        try
        {
            var json    = JsonSerializer.Serialize(payload, _relayJson);
            var content = new StringContent(json, Encoding.UTF8, "application/json");
            var http    = httpFactory.CreateClient();
            await http.PostAsync($"{_gameEngineUrl}/api/games/internal/{tableId}/event?eventName={name}", content);
        }
        catch { /* relay is best-effort; never block bot play */ }
    }

    private async Task ProcessBotActionAsync(Guid tableId, ActionRequiredPayload ar, double speed)
    {
        if (!_tables.TryGetValue(tableId, out var entry)) return;
        var bot = entry.Bots.FirstOrDefault(b => b.PlayerId == ar.PlayerId);
        if (bot is null) return;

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
