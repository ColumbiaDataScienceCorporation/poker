using PokerPlatform.Domain.Cards;
using PokerPlatform.Domain.Enums;
using PokerPlatform.GameEngine.Core.Engine;

namespace PokerPlatform.GameEngine.Tests;

public class HandEvaluatorTests
{
    private readonly HandEvaluator _sut = new();

    [Fact]
    public void RoyalFlush_IsDetected()
    {
        var cards = new[]
        {
            new Card(Rank.Ace, Suit.Hearts), new Card(Rank.King, Suit.Hearts),
            new Card(Rank.Queen, Suit.Hearts), new Card(Rank.Jack, Suit.Hearts),
            new Card(Rank.Ten, Suit.Hearts)
        };
        var result = _sut.Evaluate(cards);
        Assert.Equal(HandRank.RoyalFlush, result.Rank);
    }

    [Fact]
    public void StraightFlush_IsDetected()
    {
        var cards = new[]
        {
            new Card(Rank.Nine, Suit.Spades), new Card(Rank.Eight, Suit.Spades),
            new Card(Rank.Seven, Suit.Spades), new Card(Rank.Six, Suit.Spades),
            new Card(Rank.Five, Suit.Spades)
        };
        var result = _sut.Evaluate(cards);
        Assert.Equal(HandRank.StraightFlush, result.Rank);
    }

    [Fact]
    public void FourOfAKind_IsDetected()
    {
        var cards = new[]
        {
            new Card(Rank.Ace, Suit.Hearts), new Card(Rank.Ace, Suit.Spades),
            new Card(Rank.Ace, Suit.Diamonds), new Card(Rank.Ace, Suit.Clubs),
            new Card(Rank.King, Suit.Hearts)
        };
        var result = _sut.Evaluate(cards);
        Assert.Equal(HandRank.FourOfAKind, result.Rank);
    }

    [Fact]
    public void FullHouse_IsDetected()
    {
        var cards = new[]
        {
            new Card(Rank.King, Suit.Hearts), new Card(Rank.King, Suit.Spades),
            new Card(Rank.King, Suit.Diamonds), new Card(Rank.Jack, Suit.Clubs),
            new Card(Rank.Jack, Suit.Hearts)
        };
        var result = _sut.Evaluate(cards);
        Assert.Equal(HandRank.FullHouse, result.Rank);
    }

    [Fact]
    public void Flush_IsDetected()
    {
        var cards = new[]
        {
            new Card(Rank.Ace, Suit.Clubs), new Card(Rank.Ten, Suit.Clubs),
            new Card(Rank.Seven, Suit.Clubs), new Card(Rank.Four, Suit.Clubs),
            new Card(Rank.Two, Suit.Clubs)
        };
        var result = _sut.Evaluate(cards);
        Assert.Equal(HandRank.Flush, result.Rank);
    }

    [Fact]
    public void Straight_IsDetected()
    {
        var cards = new[]
        {
            new Card(Rank.Nine, Suit.Hearts), new Card(Rank.Eight, Suit.Clubs),
            new Card(Rank.Seven, Suit.Spades), new Card(Rank.Six, Suit.Diamonds),
            new Card(Rank.Five, Suit.Hearts)
        };
        var result = _sut.Evaluate(cards);
        Assert.Equal(HandRank.Straight, result.Rank);
    }

    [Fact]
    public void WheelStraight_AceLow_IsDetected()
    {
        var cards = new[]
        {
            new Card(Rank.Ace, Suit.Hearts), new Card(Rank.Two, Suit.Clubs),
            new Card(Rank.Three, Suit.Spades), new Card(Rank.Four, Suit.Diamonds),
            new Card(Rank.Five, Suit.Hearts)
        };
        var result = _sut.Evaluate(cards);
        Assert.Equal(HandRank.Straight, result.Rank);
        Assert.Equal(5, result.Tiebreakers[0]);
    }

    [Fact]
    public void ThreeOfAKind_IsDetected()
    {
        var cards = new[]
        {
            new Card(Rank.Queen, Suit.Hearts), new Card(Rank.Queen, Suit.Spades),
            new Card(Rank.Queen, Suit.Diamonds), new Card(Rank.King, Suit.Clubs),
            new Card(Rank.Two, Suit.Hearts)
        };
        var result = _sut.Evaluate(cards);
        Assert.Equal(HandRank.ThreeOfAKind, result.Rank);
    }

    [Fact]
    public void TwoPair_IsDetected()
    {
        var cards = new[]
        {
            new Card(Rank.King, Suit.Hearts), new Card(Rank.King, Suit.Spades),
            new Card(Rank.Three, Suit.Diamonds), new Card(Rank.Three, Suit.Clubs),
            new Card(Rank.Ace, Suit.Hearts)
        };
        var result = _sut.Evaluate(cards);
        Assert.Equal(HandRank.TwoPair, result.Rank);
    }

    [Fact]
    public void BestHandChosen_FromSevenCards()
    {
        // Hole: Ace♠ Ace♥  Board: Ace♦ Ace♣ King♠ Queen♦ Jack♣  → Four Aces
        var cards = new[]
        {
            new Card(Rank.Ace, Suit.Spades), new Card(Rank.Ace, Suit.Hearts),
            new Card(Rank.Ace, Suit.Diamonds), new Card(Rank.Ace, Suit.Clubs),
            new Card(Rank.King, Suit.Spades), new Card(Rank.Queen, Suit.Diamonds),
            new Card(Rank.Jack, Suit.Clubs)
        };
        var result = _sut.Evaluate(cards);
        Assert.Equal(HandRank.FourOfAKind, result.Rank);
    }

    [Fact]
    public void HigherHand_Wins_Comparison()
    {
        var flush = _sut.Evaluate([
            new Card(Rank.Ace,  Suit.Clubs), new Card(Rank.Ten,  Suit.Clubs),
            new Card(Rank.Seven,Suit.Clubs), new Card(Rank.Four, Suit.Clubs),
            new Card(Rank.Two,  Suit.Clubs)
        ]);
        var pair = _sut.Evaluate([
            new Card(Rank.Ace,  Suit.Hearts), new Card(Rank.Ace,  Suit.Spades),
            new Card(Rank.King, Suit.Diamonds), new Card(Rank.Queen, Suit.Clubs),
            new Card(Rank.Jack, Suit.Hearts)
        ]);
        Assert.True(flush.CompareTo(pair) > 0);
    }
}
