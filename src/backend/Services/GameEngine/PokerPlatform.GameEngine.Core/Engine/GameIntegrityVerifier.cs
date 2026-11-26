using PokerPlatform.Domain.Cards;
using PokerPlatform.GameEngine.Core.Models;

namespace PokerPlatform.GameEngine.Core.Engine;

// Verifies mathematical invariants after each hand.
// Any violation indicates a game engine bug — throws InvalidOperationException.
public static class GameIntegrityVerifier
{
    // Chip conservation: total chips across all seats must equal total before hand started.
    // Rake is the only legitimate reduction.
    public static void VerifyChipConservation(
        IReadOnlyList<SeatState> seatsBefore,
        IReadOnlyList<SeatState> seatsAfter,
        long totalRakeCollected)
    {
        long before = seatsBefore.Sum(s => s.Stack);
        long after  = seatsAfter.Sum(s => s.Stack);
        long expected = before - totalRakeCollected;

        if (after != expected)
            throw new InvalidOperationException(
                $"INTEGRITY VIOLATION: Chip conservation failed. " +
                $"Before={before} After={after} Rake={totalRakeCollected} " +
                $"Discrepancy={(after - expected)} chips.");
    }

    // No card may appear more than once in a dealt hand (hole cards + community)
    public static void VerifyNoDuplicateCards(
        IReadOnlyDictionary<Guid, Card[]> holeCards,
        IReadOnlyList<Card> communityCards)
    {
        var allCards = holeCards.Values.SelectMany(c => c).Concat(communityCards).ToList();
        var distinct = allCards.Distinct().Count();

        if (distinct != allCards.Count)
            throw new InvalidOperationException(
                $"INTEGRITY VIOLATION: Duplicate card detected in dealt hand. " +
                $"TotalCards={allCards.Count} UniqueCards={distinct}.");
    }

    // Pot total must equal sum of all chips removed from seat stacks during betting
    public static void VerifyPotBalance(
        IReadOnlyList<SeatState> seatsAtShowdown,
        long claimedPotTotal)
    {
        long actualBets = seatsAtShowdown.Sum(s => s.CurrentBet);
        if (actualBets != claimedPotTotal)
            throw new InvalidOperationException(
                $"INTEGRITY VIOLATION: Pot imbalance. " +
                $"SumOfBets={actualBets} ClaimedPot={claimedPotTotal}.");
    }

    // Winning amounts must not exceed the pot they are eligible for
    public static void VerifyWinningsDoNotExceedPots(
        IReadOnlyList<HandResult> results,
        IReadOnlyList<PotResult> pots)
    {
        long totalPot      = pots.Sum(p => p.Amount);
        long totalWinnings = results.Where(r => r.NetAmount > 0).Sum(r => r.NetAmount);

        if (totalWinnings > totalPot)
            throw new InvalidOperationException(
                $"INTEGRITY VIOLATION: Winners received more than the pot. " +
                $"TotalPot={totalPot} TotalWinnings={totalWinnings}.");
    }
}
