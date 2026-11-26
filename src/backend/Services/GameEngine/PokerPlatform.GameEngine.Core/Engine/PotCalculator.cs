using PokerPlatform.GameEngine.Core.Models;

namespace PokerPlatform.GameEngine.Core.Engine;

public static class PotCalculator
{
    // Builds main pot and side pots from seat states.
    // Players are eligible for a pot only up to the amount they contributed.
    public static IReadOnlyList<PotResult> Calculate(IReadOnlyList<SeatState> seats)
    {
        var bettors = seats
            .Where(s => s.CurrentBet > 0)
            .OrderBy(s => s.CurrentBet)
            .ToList();

        if (bettors.Count == 0) return [];

        var pots      = new List<PotResult>();
        var remaining = bettors.Select(s => (s.PlayerId, Bet: s.CurrentBet)).ToList();
        var processed = new HashSet<Guid>();

        while (remaining.Count > 0)
        {
            long cap      = remaining.Min(r => r.Bet);
            long potTotal = remaining.Sum(r => Math.Min(r.Bet, cap));
            var eligible  = remaining.Select(r => r.PlayerId).ToList();

            pots.Add(new PotResult { Amount = potTotal, EligiblePlayers = eligible.AsReadOnly() });

            // Deduct cap from everyone; remove anyone who is exhausted
            remaining = remaining
                .Select(r => (r.PlayerId, Bet: r.Bet - cap))
                .Where(r => r.Bet > 0)
                .ToList();
        }

        return pots;
    }

    public static long CalculateRake(long pot, decimal rakePercent = 0.05m, long cap = 500_00)
    {
        long rake = (long)Math.Floor(pot * rakePercent);
        return Math.Min(rake, cap);
    }
}

