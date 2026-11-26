using PokerPlatform.Domain.Cards;
using PokerPlatform.Domain.Enums;

namespace PokerPlatform.GameEngine.Core.Engine;

public sealed class HandEvaluator
{
    // Evaluates the best 5-card hand out of up to 7 cards (2 hole + 5 community)
    public HandEvaluation Evaluate(IReadOnlyList<Card> cards)
    {
        if (cards.Count < 2 || cards.Count > 7)
            throw new ArgumentException("Must provide 2–7 cards.", nameof(cards));

        var combos = GetCombinations(cards, 5);
        HandEvaluation best = default;
        foreach (var combo in combos)
        {
            var eval = EvaluateFive(combo);
            if (eval.CompareTo(best) > 0)
                best = eval;
        }
        return best;
    }

    private static HandEvaluation EvaluateFive(Card[] five)
    {
        Array.Sort(five, (a, b) => ((int)b.Rank).CompareTo((int)a.Rank));

        bool isFlush    = five.All(c => c.Suit == five[0].Suit);
        bool isStraight = IsStraight(five, out int straightHighRank);
        var  groups     = five.GroupBy(c => c.Rank)
                              .OrderByDescending(g => g.Count())
                              .ThenByDescending(g => (int)g.Key)
                              .ToArray();
        var  ranks      = groups.Select(g => (int)g.Key).ToArray();
        var  counts     = groups.Select(g => g.Count()).ToArray();

        HandRank handRank;
        int[]    tiebreakers;

        if (isFlush && isStraight && straightHighRank == 14)
        {
            handRank    = HandRank.RoyalFlush;
            tiebreakers = [straightHighRank];
        }
        else if (isFlush && isStraight)
        {
            handRank    = HandRank.StraightFlush;
            tiebreakers = [straightHighRank];
        }
        else if (counts[0] == 4)
        {
            handRank    = HandRank.FourOfAKind;
            tiebreakers = [ranks[0], ranks[1]];
        }
        else if (counts[0] == 3 && counts[1] == 2)
        {
            handRank    = HandRank.FullHouse;
            tiebreakers = [ranks[0], ranks[1]];
        }
        else if (isFlush)
        {
            handRank    = HandRank.Flush;
            tiebreakers = five.OrderByDescending(c => (int)c.Rank).Select(c => (int)c.Rank).ToArray();
        }
        else if (isStraight)
        {
            handRank    = HandRank.Straight;
            tiebreakers = [straightHighRank];
        }
        else if (counts[0] == 3)
        {
            handRank    = HandRank.ThreeOfAKind;
            tiebreakers = [ranks[0], ranks[1], ranks[2]];
        }
        else if (counts[0] == 2 && counts[1] == 2)
        {
            handRank    = HandRank.TwoPair;
            tiebreakers = [ranks[0], ranks[1], ranks[2]];
        }
        else if (counts[0] == 2)
        {
            handRank    = HandRank.OnePair;
            tiebreakers = [ranks[0], ranks[1], ranks[2], ranks[3]];
        }
        else
        {
            handRank    = HandRank.HighCard;
            tiebreakers = five.OrderByDescending(c => (int)c.Rank).Select(c => (int)c.Rank).ToArray();
        }

        return new HandEvaluation(handRank, tiebreakers, five);
    }

    private static bool IsStraight(Card[] sorted, out int highRank)
    {
        var ranks = sorted.Select(c => (int)c.Rank).Distinct().OrderByDescending(r => r).ToList();

        // Wheel straight: A-2-3-4-5
        if (ranks.SequenceEqual([14, 5, 4, 3, 2]))
        {
            highRank = 5;
            return true;
        }

        if (ranks.Count == 5 && ranks[0] - ranks[4] == 4)
        {
            highRank = ranks[0];
            return true;
        }

        highRank = 0;
        return false;
    }

    private static IEnumerable<Card[]> GetCombinations(IReadOnlyList<Card> cards, int choose)
    {
        int n = cards.Count;
        var indices = Enumerable.Range(0, choose).ToArray();
        while (true)
        {
            yield return indices.Select(i => cards[i]).ToArray();

            int i = choose - 1;
            while (i >= 0 && indices[i] == n - choose + i) i--;
            if (i < 0) yield break;
            indices[i]++;
            for (int j = i + 1; j < choose; j++)
                indices[j] = indices[j - 1] + 1;
        }
    }
}

public readonly struct HandEvaluation : IComparable<HandEvaluation>
{
    public HandRank Rank        { get; }
    public int[]    Tiebreakers { get; }
    public Card[]   Cards       { get; }

    public HandEvaluation(HandRank rank, int[] tiebreakers, Card[] cards)
    {
        Rank        = rank;
        Tiebreakers = tiebreakers;
        Cards       = cards;
    }

    public int CompareTo(HandEvaluation other)
    {
        int rankCmp = Rank.CompareTo(other.Rank);
        if (rankCmp != 0) return rankCmp;

        int len = Math.Min(Tiebreakers.Length, other.Tiebreakers.Length);
        for (int i = 0; i < len; i++)
        {
            int cmp = Tiebreakers[i].CompareTo(other.Tiebreakers[i]);
            if (cmp != 0) return cmp;
        }
        return 0;
    }
}
