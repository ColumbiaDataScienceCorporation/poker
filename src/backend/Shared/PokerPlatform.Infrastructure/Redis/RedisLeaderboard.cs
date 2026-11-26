using StackExchange.Redis;

namespace PokerPlatform.Infrastructure.Redis;

// Manages sorted-set leaderboards in Redis.
// Score = metric value as a double (chips in cents, rate × 10000, or count).
public sealed class RedisLeaderboard(IConnectionMultiplexer mux)
{
    private readonly IDatabase _db = mux.GetDatabase();

    private static string Key(string metric) => $"leaderboard:{metric}";

    public Task UpdateScoreAsync(string metric, string memberId, double score) =>
        _db.SortedSetAddAsync(Key(metric), memberId, score, SortedSetWhen.Always);

    public Task IncrementScoreAsync(string metric, string memberId, double by) =>
        _db.SortedSetIncrementAsync(Key(metric), memberId, by);

    // Returns top N entries descending (highest score first)
    public async Task<IReadOnlyList<(string MemberId, double Score, long Rank)>> GetTopAsync(
        string metric, int limit = 20)
    {
        var entries = await _db.SortedSetRangeByRankWithScoresAsync(
            Key(metric), 0, limit - 1, Order.Descending);

        return entries
            .Select((e, i) => (MemberId: e.Element.ToString(), Score: e.Score, Rank: (long)(i + 1)))
            .ToList();
    }

    public async Task<long> GetRankAsync(string metric, string memberId)
    {
        // Redis rank is 0-based ascending; negate for descending rank
        var rank = await _db.SortedSetRankAsync(Key(metric), memberId, Order.Descending);
        return rank.HasValue ? rank.Value + 1 : -1;
    }

    public async Task<double?> GetScoreAsync(string metric, string memberId)
    {
        var score = await _db.SortedSetScoreAsync(Key(metric), memberId);
        return score;
    }
}
