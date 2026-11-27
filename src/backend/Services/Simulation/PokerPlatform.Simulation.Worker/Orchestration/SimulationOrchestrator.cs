using System.Collections.Concurrent;
using PokerPlatform.Domain.Enums;
using PokerPlatform.GameEngine.Core.Engine;
using PokerPlatform.GameEngine.Core.Models;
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

public sealed class SimulationOrchestrator(ILogger<SimulationOrchestrator> logger, LobbyBridge? lobbyBridge = null) : IDisposable
{
    private readonly ConcurrentDictionary<Guid, (GameStateMachine Machine, List<BotPlayer> Bots)> _tables = new();
    private readonly ConcurrentBag<double> _actionLatencies = [];
    private long   _handsCompleted;
    private bool   _running;
    private SimulationConfig? _config;
    private DateTime _startedAt;
    private CancellationTokenSource _cts = new();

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
            if (e.Type == GameEventType.HandComplete)
                Interlocked.Increment(ref _handsCompleted);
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
                var (machine, _) = _tables[tableId];
                machine.StartHand(handCount % machine.ActiveTableCount());
                handCount++;

                // Wait for hand to complete
                int timeout = (int)(60_000 / config.SpeedMultiplier);
                var deadline = DateTime.UtcNow.AddMilliseconds(timeout);
                while (machine.Status != Domain.Enums.GameStatus.Complete
                       && DateTime.UtcNow < deadline
                       && !_cts.Token.IsCancellationRequested)
                    await Task.Delay(50, _cts.Token);

                // Brief pause between hands
                await Task.Delay((int)(2000 / config.SpeedMultiplier), _cts.Token);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { logger.LogWarning(ex, "Hand loop error on table {TableId}", tableId); }
        }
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

    public void Dispose() => _cts.Dispose();
}

// Extension method for GameStateMachine to get active count (for dealer rotation)
internal static class GameStateMachineExtensions
{
    public static int ActiveTableCount(this GameStateMachine _) => 1; // placeholder
}
