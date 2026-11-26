namespace PokerPlatform.GameEngine.Core.Models;

public sealed class SeatState
{
    public int      SeatNumber  { get; init; }
    public Guid     PlayerId    { get; init; }
    public string   DisplayName { get; init; } = string.Empty;
    public long     Stack       { get; set; }         // chips in cents
    public long     CurrentBet  { get; set; }
    public bool     IsFolded    { get; set; }
    public bool     IsAllIn     { get; set; }
    public bool     IsSittingOut{ get; set; }
    public bool     IsActive    => !IsFolded && !IsSittingOut && Stack + CurrentBet > 0;
}

public sealed class PotResult
{
    public long              Amount  { get; init; }
    public IReadOnlyList<Guid> EligiblePlayers { get; init; } = [];
}
