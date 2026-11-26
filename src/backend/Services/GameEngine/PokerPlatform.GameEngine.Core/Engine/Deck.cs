using System.Security.Cryptography;
using PokerPlatform.Domain.Cards;

namespace PokerPlatform.GameEngine.Core.Engine;

public sealed class Deck
{
    private readonly Card[] _cards = new Card[52];
    private int _position;

    public Deck()
    {
        for (int i = 0; i < 52; i++)
            _cards[i] = Card.FromIndex(i);
        Shuffle();
    }

    // Fisher-Yates shuffle with CSPRNG
    public void Shuffle()
    {
        _position = 0;
        for (int i = 51; i > 0; i--)
        {
            int j = RandomNumberGenerator.GetInt32(0, i + 1);
            (_cards[i], _cards[j]) = (_cards[j], _cards[i]);
        }
    }

    public Card Deal()
    {
        if (_position >= 52)
            throw new InvalidOperationException("Deck is exhausted.");
        return _cards[_position++];
    }

    // Burns one card before dealing community cards per poker protocol
    public Card Burn() => Deal();

    public int RemainingCards => 52 - _position;
}
