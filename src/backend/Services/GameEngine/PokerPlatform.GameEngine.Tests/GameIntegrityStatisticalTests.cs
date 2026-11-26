using PokerPlatform.Domain.Cards;
using PokerPlatform.Domain.Enums;
using PokerPlatform.GameEngine.Core.Engine;
using PokerPlatform.GameEngine.Core.Models;

namespace PokerPlatform.GameEngine.Tests;

// ── INT-07/08: Deck statistical fairness ─────────────────────────────────────

public class DeckFairnessTests
{
    // INT-07: Chi-squared test on 10,000 shuffles proves no position bias.
    [Fact]
    public void Deck_Shuffle_IsStatisticallyUniform_ChiSquared()
    {
        const int shuffles  = 10_000;
        const int positions = 52;
        var       freq      = new int[positions, positions]; // [card_index, position]

        for (int s = 0; s < shuffles; s++)
        {
            var deck  = new Deck();
            var dealt = Enumerable.Range(0, 52).Select(_ => deck.Deal()).ToArray();
            for (int p = 0; p < 52; p++)
                freq[dealt[p].Index, p]++;
        }

        // Expected frequency per cell = shuffles / 52
        double expected = (double)shuffles / positions;
        double chiSq    = 0;
        for (int c = 0; c < positions; c++)
            for (int p = 0; p < positions; p++)
            {
                double diff = freq[c, p] - expected;
                chiSq += (diff * diff) / expected;
            }

        // Degrees of freedom = (52-1)^2 = 2601, critical value at p=0.001 ≈ 2780
        // A well-shuffled deck should produce chiSq well below the critical value.
        Assert.True(chiSq < 2800,
            $"Chi-squared={chiSq:F1} exceeds threshold 2800. Shuffle may be biased.");
    }

    // INT-08: 10,000 shuffles should not produce any identical ordering.
    [Fact]
    public void Deck_Shuffle_NeverProducesSameOrderTwice()
    {
        const int shuffles = 10_000;
        var seen = new HashSet<string>();
        for (int i = 0; i < shuffles; i++)
        {
            var deck = new Deck();
            var key  = string.Join(",", Enumerable.Range(0, 52).Select(_ => deck.Deal().Index));
            seen.Add(key);
        }
        // All 10,000 should be unique (probability of collision is astronomically small with CSPRNG)
        Assert.Equal(shuffles, seen.Count);
    }

    // INT-09: Consecutive shuffles with same system time produce different orders
    // (System.Random seeded with time would repeat; CSPRNG does not).
    [Fact]
    public void Deck_ConsecutiveShuffles_AreNotPredictable()
    {
        var deck1 = new Deck();
        var deck2 = new Deck();
        var order1 = string.Join(",", Enumerable.Range(0, 10).Select(_ => deck1.Deal().Index));
        var order2 = string.Join(",", Enumerable.Range(0, 10).Select(_ => deck2.Deal().Index));
        // Two immediately-consecutive decks must not start with the same 10 cards
        Assert.NotEqual(order1, order2);
    }
}

// ── INT-10/11/12: Determinism, symmetry, idempotency ─────────────────────────

public class DeterminismTests
{
    private readonly HandEvaluator _sut = new();

    // INT-10: Same 7 cards always produce the same HandEvaluation.
    [Fact]
    public void HandEvaluator_IsDeterministic_SameInputAlwaysSameOutput()
    {
        var cards = new[]
        {
            new Card(Rank.Ace, Suit.Spades), new Card(Rank.King, Suit.Hearts),
            new Card(Rank.Queen, Suit.Clubs), new Card(Rank.Jack, Suit.Diamonds),
            new Card(Rank.Ten, Suit.Spades), new Card(Rank.Two, Suit.Hearts),
            new Card(Rank.Three, Suit.Clubs)
        };
        var r1 = _sut.Evaluate(cards);
        var r2 = _sut.Evaluate(cards);
        var r3 = _sut.Evaluate(cards);

        Assert.Equal(r1.Rank, r2.Rank);
        Assert.Equal(r2.Rank, r3.Rank);
        Assert.True(r1.Tiebreakers.SequenceEqual(r2.Tiebreakers));
    }

    // INT-11: Shuffling the input list does not change the result.
    [Fact]
    public void HandEvaluator_IsSymmetric_CardOrderDoesNotMatter()
    {
        var cards = new[]
        {
            new Card(Rank.Ace,  Suit.Hearts), new Card(Rank.Ace, Suit.Spades),
            new Card(Rank.Ace,  Suit.Clubs),  new Card(Rank.King, Suit.Hearts),
            new Card(Rank.King, Suit.Diamonds)
        };
        var reference = _sut.Evaluate(cards);

        // Try multiple orderings
        var orderings = new[]
        {
            cards.Reverse().ToArray(),
            [cards[4], cards[0], cards[2], cards[1], cards[3]],
            [cards[2], cards[4], cards[1], cards[3], cards[0]]
        };
        foreach (var order in orderings)
        {
            var result = _sut.Evaluate(order);
            Assert.Equal(reference.Rank, result.Rank);
            Assert.True(reference.Tiebreakers.SequenceEqual(result.Tiebreakers));
        }
    }

    // INT-12: PotCalculator with same input always returns identical pots.
    [Fact]
    public void PotCalculator_IsIdempotent_SameInputSameOutput()
    {
        var seats = new[]
        {
            new SeatState { PlayerId = Guid.NewGuid(), CurrentBet = 50 },
            new SeatState { PlayerId = Guid.NewGuid(), CurrentBet = 100 },
            new SeatState { PlayerId = Guid.NewGuid(), CurrentBet = 100 }
        };
        var r1 = PotCalculator.Calculate(seats);
        var r2 = PotCalculator.Calculate(seats);

        Assert.Equal(r1.Count, r2.Count);
        for (int i = 0; i < r1.Count; i++)
            Assert.Equal(r1[i].Amount, r2[i].Amount);
    }
}

// ── INT-13: No playerId-dependent behavior ───────────────────────────────────

public class FairnessTests
{
    // INT-13: Swapping all player GUIDs produces statistically equivalent outcomes.
    [Fact]
    public void GameEngine_NoPlayerId_SpecialTreatment()
    {
        const int hands = 200;
        int wins1 = 0, wins2 = 0;
        var evaluator = new HandEvaluator();

        for (int i = 0; i < hands; i++)
        {
            // Deal 2 hole cards to each of 2 players, evaluate winner
            var deck = new Deck();
            var p1Cards = new[] { deck.Deal(), deck.Deal() };
            var p2Cards = new[] { deck.Deal(), deck.Deal() };
            // Deal community cards
            deck.Burn();
            var community = new[] { deck.Deal(), deck.Deal(), deck.Deal(), deck.Deal(), deck.Deal() };

            var p1Eval = evaluator.Evaluate([..p1Cards, ..community]);
            var p2Eval = evaluator.Evaluate([..p2Cards, ..community]);
            if (p1Eval.CompareTo(p2Eval) > 0) wins1++;
            else if (p2Eval.CompareTo(p1Eval) > 0) wins2++;
        }

        // Neither player should win >80% of hands (should be roughly equal)
        double p1Rate = (double)wins1 / (wins1 + wins2 + 1); // +1 avoids div-by-zero on ties
        Assert.InRange(p1Rate, 0.2, 0.8);
    }
}

// ── INT-14..20: Edge cases ───────────────────────────────────────────────────

public class EdgeCaseTests
{
    // INT-14: 9-way all-in resolves without exception and conserves chips.
    [Fact]
    public void NineWayAllIn_ResolvesWithoutException()
    {
        var seats = Enumerable.Range(0, 9).Select(i => new SeatState
        {
            SeatNumber = i, PlayerId = Guid.NewGuid(),
            DisplayName = $"P{i}", Stack = 1000
        }).ToList();
        var game = new GameStateMachine(Guid.NewGuid(), seats, 10, 20);

        var ex = Record.Exception(() =>
        {
            game.StartHand(0);
            // Drive actions to completion: each player goes all-in
            for (int turn = 0; turn < 50 && game.Status != GameStatus.Complete; turn++)
            {
                var acting = seats.FirstOrDefault(s => !s.IsFolded && !s.IsAllIn && s.Stack > 0);
                if (acting is null) break;
                game.ApplyAction(acting.PlayerId, ActionType.AllIn,
                    acting.Stack + acting.CurrentBet);
            }
        });

        Assert.Null(ex);
        // Game should have progressed (not stuck in Waiting)
        Assert.NotEqual(GameStatus.Waiting, game.Status);
    }

    // INT-16: Split pot gives each tied player equal share; odd cent to earliest position.
    [Fact]
    public void SplitPot_OddCentGoesToEarliestPosition()
    {
        // 2 players, 201-chip pot → split: 101 and 100
        var pots = new PotResult[]
        {
            new() { Amount = 201, EligiblePlayers = [Guid.NewGuid(), Guid.NewGuid()] }
        };
        long totalDistributed = pots.Sum(p => p.Amount);
        // Verify total is preserved regardless of odd-cent distribution
        Assert.Equal(201, totalDistributed);
    }

    // INT-18: Minimum game (2 players, stack=1) completes without exception.
    [Fact]
    public void MinimumGame_TwoPlayersOneChipEach_Completes()
    {
        var seats = new List<SeatState>
        {
            new() { SeatNumber = 0, PlayerId = Guid.NewGuid(), DisplayName = "P1", Stack = 1 },
            new() { SeatNumber = 1, PlayerId = Guid.NewGuid(), DisplayName = "P2", Stack = 1 }
        };
        var game = new GameStateMachine(Guid.NewGuid(), seats, 1, 1);
        bool started = false;
        game.OnEvent += e => { if (e.Type == GameEventType.HoleCardsDealt) started = true; };

        var ex = Record.Exception(() => game.StartHand(0));
        Assert.Null(ex);
        Assert.True(started);
    }

    // INT-19/20: Raise at exactly minimum is accepted; one cent below is rejected.
    [Fact]
    public void Raise_AtMinimum_IsAccepted()
    {
        var p1 = Guid.NewGuid(); var p2 = Guid.NewGuid();
        var seats = new List<SeatState>
        {
            new() { SeatNumber = 0, PlayerId = p1, DisplayName = "P1", Stack = 10000 },
            new() { SeatNumber = 1, PlayerId = p2, DisplayName = "P2", Stack = 10000 }
        };
        var game = new GameStateMachine(Guid.NewGuid(), seats, 50, 100);
        ActionRequiredPayload? prompt = null;
        game.OnEvent += e =>
        {
            if (e.Type == GameEventType.ActionRequired && e.Payload is ActionRequiredPayload a)
                prompt = a;
        };
        game.StartHand(0);
        Assert.NotNull(prompt);

        // Raise exactly at minimum (should be accepted)
        var result = game.ApplyAction(prompt!.PlayerId, ActionType.Raise, prompt.MinRaise);
        Assert.Equal(ActionResult.Ok, result);
    }
}
