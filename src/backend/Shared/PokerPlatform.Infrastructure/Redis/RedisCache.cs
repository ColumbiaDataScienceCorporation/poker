using System.Text.Json;
using StackExchange.Redis;

namespace PokerPlatform.Infrastructure.Redis;

public sealed class RedisCache(IConnectionMultiplexer mux)
{
    private readonly IDatabase _db = mux.GetDatabase();

    public async Task SetAsync<T>(string key, T value, TimeSpan? expiry = null)
    {
        var json = JsonSerializer.Serialize(value);
        if (expiry.HasValue)
            await _db.StringSetAsync(key, json, expiry.Value);
        else
            await _db.StringSetAsync(key, json);
    }

    public async Task<T?> GetAsync<T>(string key)
    {
        var value = await _db.StringGetAsync(key);
        return value.HasValue ? JsonSerializer.Deserialize<T>((string)value!) : default;
    }

    public Task DeleteAsync(string key) => _db.KeyDeleteAsync(key);

    public Task IncrementAsync(string key, long by = 1) => _db.StringIncrementAsync(key, by);

    public async Task<long> GetCounterAsync(string key) =>
        (long?)await _db.StringGetAsync(key) ?? 0;

    // Atomic hash field set for game state
    public Task HashSetAsync(string key, string field, string value) =>
        _db.HashSetAsync(key, field, value);

    public async Task<string?> HashGetAsync(string key, string field) =>
        (await _db.HashGetAsync(key, field)).ToString();
}
