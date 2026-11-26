namespace PokerPlatform.Domain.Enums;

public enum LeaderboardMetric
{
    WinRateBb100,    // big blinds won per 100 hands
    TotalProfit,     // net chips won all-time (cents)
    HandsPlayed,     // total hands count
    Vpip,            // voluntarily put money in pot %
    TopWinStreak     // longest winning streak in hands
}
