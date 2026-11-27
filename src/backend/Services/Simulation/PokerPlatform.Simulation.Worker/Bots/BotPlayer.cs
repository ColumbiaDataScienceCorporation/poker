using PokerPlatform.Domain.Enums;

namespace PokerPlatform.Simulation.Worker.Bots;

public sealed record BotProfileConfig(
    string Name,
    double Vpip,              // 0–1: how often enters pot voluntarily
    double Pfr,               // 0–1: pre-flop raise frequency
    double AggressionFactor,
    double BluffFrequency,
    int    ActionDelayMinMs,
    int    ActionDelayMaxMs
);

public static class BotProfiles
{
    public static readonly BotProfileConfig Nit = new(
        "Nit", Vpip: 0.12, Pfr: 0.08, AggressionFactor: 1.2, BluffFrequency: 0.02,
        ActionDelayMinMs: 2000, ActionDelayMaxMs: 8000);

    public static readonly BotProfileConfig Tag = new(
        "Tag", Vpip: 0.22, Pfr: 0.18, AggressionFactor: 2.5, BluffFrequency: 0.08,
        ActionDelayMinMs: 1500, ActionDelayMaxMs: 6000);

    public static readonly BotProfileConfig Lag = new(
        "Lag", Vpip: 0.42, Pfr: 0.32, AggressionFactor: 3.0, BluffFrequency: 0.20,
        ActionDelayMinMs: 800, ActionDelayMaxMs: 4000);

    public static readonly BotProfileConfig CallingStation = new(
        "CallingStation", Vpip: 0.65, Pfr: 0.05, AggressionFactor: 0.5, BluffFrequency: 0.01,
        ActionDelayMinMs: 500, ActionDelayMaxMs: 3000);

    public static readonly BotProfileConfig Random = new(
        "Random", Vpip: 0.5, Pfr: 0.5, AggressionFactor: 1.0, BluffFrequency: 0.5,
        ActionDelayMinMs: 200, ActionDelayMaxMs: 1500);

    public static BotProfileConfig FromEnum(BotProfile profile) => profile switch
    {
        BotProfile.Nit            => Nit,
        BotProfile.Tag            => Tag,
        BotProfile.Lag            => Lag,
        BotProfile.CallingStation => CallingStation,
        _                         => Random
    };
}

public sealed class BotPlayer(BotProfileConfig profile, Guid playerId)
{
    public Guid            PlayerId             { get; } = playerId;
    public BotProfileConfig Profile             { get; } = profile;
    public string?         DisplayNameOverride  { get; set; }

    public async Task<(ActionType Action, long Amount)> DecideActionAsync(
        ActionType[] validActions, long callAmount, long minRaise, long maxRaise,
        double handStrength, // 0–1 estimate
        double speedMultiplier = 1.0,
        CancellationToken ct = default)
    {
        // Scale delays down proportionally so hands complete at the compressed speed
        int minDelay = Math.Max(1, (int)(Profile.ActionDelayMinMs / speedMultiplier));
        int maxDelay = Math.Max(minDelay, (int)(Profile.ActionDelayMaxMs / speedMultiplier));
        int delay = Random.Shared.Next(minDelay, maxDelay);
        await Task.Delay(delay, ct);

        // Probabilistic decision based on profile + hand strength
        double rand = Random.Shared.NextDouble();

        if (!validActions.Contains(ActionType.Call) && validActions.Contains(ActionType.Check))
        {
            // Facing no bet: check or raise
            if (handStrength > 0.75 && rand < Profile.Pfr && validActions.Contains(ActionType.Raise))
                return (ActionType.Raise, minRaise + (long)((maxRaise - minRaise) * 0.33));
            if (rand < Profile.BluffFrequency && validActions.Contains(ActionType.Raise))
                return (ActionType.Raise, minRaise);
            return (ActionType.Check, 0);
        }

        // Facing a bet
        double foldThreshold = 1.0 - Profile.Vpip - (handStrength * 0.4);
        if (rand < Math.Max(0, foldThreshold))
            return (ActionType.Fold, 0);

        if (handStrength > 0.80 && rand < Profile.AggressionFactor / 10.0
                && validActions.Contains(ActionType.Raise))
            return (ActionType.Raise, Math.Min(minRaise * 3, maxRaise));

        return validActions.Contains(ActionType.Call)
            ? (ActionType.Call, callAmount)
            : (ActionType.Fold, 0);
    }
}
