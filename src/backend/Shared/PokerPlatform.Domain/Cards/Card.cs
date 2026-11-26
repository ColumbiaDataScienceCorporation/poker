namespace PokerPlatform.Domain.Cards;

public readonly record struct Card(Rank Rank, Suit Suit)
{
    public static Card FromIndex(int index)
    {
        if (index < 0 || index > 51) throw new ArgumentOutOfRangeException(nameof(index));
        return new Card((Rank)(index % 13 + 2), (Suit)(index / 13));
    }

    public int Index => ((int)Suit * 13) + ((int)Rank - 2);

    public override string ToString() => $"{Rank}{SuitSymbol}";

    private string SuitSymbol => Suit switch
    {
        Suit.Clubs    => "♣",
        Suit.Diamonds => "♦",
        Suit.Hearts   => "♥",
        Suit.Spades   => "♠",
        _             => "?"
    };
}
