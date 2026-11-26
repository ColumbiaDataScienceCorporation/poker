using PokerPlatform.Domain.Enums;

namespace PokerPlatform.GameEngine.Core.Engine;

public sealed record ActionRequiredPayload(
    Guid         PlayerId,
    ActionType[] ValidActions,
    long         CallAmount,
    long         MinRaise,
    long         MaxRaise,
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
    long                      BigBlind   // included so consumers can calculate BB/100
);
