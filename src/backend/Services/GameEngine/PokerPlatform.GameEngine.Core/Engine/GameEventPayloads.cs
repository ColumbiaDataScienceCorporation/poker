using PokerPlatform.Domain.Enums;

namespace PokerPlatform.GameEngine.Core.Engine;

public sealed record ActionRequiredPayload(
    Guid         PlayerId,
    ActionType[] ValidActions,
    long         CallAmount,
    long         MinRaise,
    long         MaxRaise,
    long         Stack,
    DateTimeOffset TimeoutAt
);

public sealed record PlayerActedPayload(
    Guid       PlayerId,
    ActionType Action,
    long       Amount,
    GameStatus Street,
    bool       AutoFolded = false
);

public sealed record StreetAdvancedPayload(
    GameStatus Street,
    Domain.Cards.Card[] CommunityCards
);

public sealed record HoleCardsDealtPayload(
    IReadOnlyDictionary<Guid, Domain.Cards.Card[]> HoleCards
);

public sealed record HandCompletePayload(
    IReadOnlyList<HandResult> Results,
    Domain.Cards.Card[]       CommunityCards,
    long                      BigBlind,
    // Hole cards of every player who reached showdown (not folded)
    IReadOnlyDictionary<Guid, Domain.Cards.Card[]>? ShowdownHands = null,
    // Total chips each player contributed to the pot this hand
    IReadOnlyDictionary<Guid, long>? Contributions = null,
    // Each player's stack after the pot was awarded — used by the frontend to update stacks immediately
    IReadOnlyDictionary<Guid, long>? FinalStacks = null
);

// Broadcast at the start of every hand so clients can populate the table view
public sealed record GameStartedPayload(
    long                     HandNumber,
    int                      DealerSeat,
    long                     SmallBlind,
    long                     BigBlind,
    IReadOnlyList<SeatSnapshot> Seats
);

public sealed record SeatSnapshot(
    int    SeatNumber,
    Guid   PlayerId,
    string DisplayName,
    long   Stack
);
