using PokerPlatform.Domain.Enums;
using PokerPlatform.GameEngine.Core.Engine;
using PokerPlatform.GameEngine.Core.Models;
using PokerPlatform.Simulation.Worker.Bots;

namespace PokerPlatform.Simulation.Tests;

public class BotPlayerTests
{
    // ── Profile definitions ───────────────────────────────────────────────────

    [Fact]
    public void AllProfiles_HavePositiveDelays()
    {
        var profiles = new[] { BotProfiles.Nit, BotProfiles.Tag, BotProfiles.Lag,
                               BotProfiles.CallingStation, BotProfiles.Random };
        foreach (var p in profiles)
        {
            Assert.True(p.ActionDelayMinMs > 0);
            Assert.True(p.ActionDelayMaxMs >= p.ActionDelayMinMs);
        }
    }

    [Fact]
    public void NitProfile_HasLowerVpipThanLag()
    {
        Assert.True(BotProfiles.Nit.Vpip < BotProfiles.Lag.Vpip);
    }

    [Fact]
    public void TagProfile_HasHigherPfrThanCallingStation()
    {
        Assert.True(BotProfiles.Tag.Pfr > BotProfiles.CallingStation.Pfr);
    }

    // ── Decision logic ────────────────────────────────────────────────────────

    [Fact]
    public async Task BotPlayer_AlwaysFolds_WhenFoldIsOnlyOption()
    {
        var bot = new BotPlayer(BotProfiles.Tag, Guid.NewGuid());
        var (action, _) = await bot.DecideActionAsync(
            [ActionType.Fold], callAmount: 0, minRaise: 100, maxRaise: 1000,
            handStrength: 0.1);
        Assert.Equal(ActionType.Fold, action);
    }

    [Fact]
    public async Task BotPlayer_NeverRaises_BelowMinRaise()
    {
        var bot = new BotPlayer(BotProfiles.Lag, Guid.NewGuid());
        for (int i = 0; i < 20; i++)
        {
            var (action, amount) = await bot.DecideActionAsync(
                [ActionType.Fold, ActionType.Call, ActionType.Raise, ActionType.AllIn],
                callAmount: 100, minRaise: 200, maxRaise: 1000,
                handStrength: 0.9);
            if (action == ActionType.Raise)
                Assert.True(amount >= 200, $"Raise amount {amount} is below minRaise 200");
        }
    }

    [Fact]
    public async Task BotPlayer_DecideAction_ReturnsValidActionType()
    {
        var bot = new BotPlayer(BotProfiles.Random, Guid.NewGuid());
        var validActions = new[] { ActionType.Fold, ActionType.Call, ActionType.Raise };

        for (int i = 0; i < 10; i++)
        {
            var (action, _) = await bot.DecideActionAsync(
                validActions, callAmount: 50, minRaise: 100, maxRaise: 500,
                handStrength: 0.5);
            Assert.Contains(action, validActions);
        }
    }

    // ── Simulation orchestration ──────────────────────────────────────────────

    [Fact]
    public void SimulationConfig_DefaultValues_AreReasonable()
    {
        var config = new PokerPlatform.Simulation.Worker.Orchestration.SimulationConfig(
            TableCount: 5, BotsPerTable: 4);

        Assert.Equal(5, config.TableCount);
        Assert.Equal(4, config.BotsPerTable);
        Assert.Equal(1.0, config.SpeedMultiplier);
        Assert.Equal(SimulationMode.SteadyState, config.Mode);
    }

    [Fact]
    public void Metrics_ReturnsZeros_BeforeStart()
    {
        var orchestrator = new PokerPlatform.Simulation.Worker.Orchestration.SimulationOrchestrator(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<
                PokerPlatform.Simulation.Worker.Orchestration.SimulationOrchestrator>.Instance);

        var metrics = orchestrator.GetMetrics();
        Assert.Equal(0, metrics.ActiveTables);
        Assert.Equal(0, metrics.ActiveBots);
        Assert.Equal(0, metrics.HandsCompleted);
    }
}
