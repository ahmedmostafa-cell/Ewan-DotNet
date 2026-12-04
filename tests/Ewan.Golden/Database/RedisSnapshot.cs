using Ewan.Golden.Model;
using StackExchange.Redis;

namespace Ewan.Golden.Database;

/// <summary>String keys of Redis databases 0 and 1 (Laravel default + cache connections), before/after a step.</summary>
public sealed class RedisSnapshot
{
    private RedisSnapshot(Dictionary<(int Db, string Key), string> values) => Values = values;

    public IReadOnlyDictionary<(int Db, string Key), string> Values { get; }

    public static async Task<RedisSnapshot> TakeAsync(IConnectionMultiplexer redis)
    {
        ArgumentNullException.ThrowIfNull(redis);
        var values = new Dictionary<(int, string), string>();
        var server = redis.GetServers()[0];
        foreach (var db in new[] { 0, 1 })
        {
            var database = redis.GetDatabase(db);
            await foreach (var key in server.KeysAsync(db))
            {
                var type = await database.KeyTypeAsync(key).ConfigureAwait(false);
                values[(db, key.ToString())] = type == RedisType.String
                    ? (await database.StringGetAsync(key).ConfigureAwait(false)).ToString()
                    : "<" + type.ToString().ToLowerInvariant() + ">";
            }
        }

        return new RedisSnapshot(values);
    }

    internal static RedisSnapshot FromValues(Dictionary<(int, string), string> values) => new(values);

    public static IReadOnlyList<RedisChange> Diff(RedisSnapshot before, RedisSnapshot after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        return before.Values.Keys.Union(after.Values.Keys)
            .OrderBy(k => k.Db).ThenBy(k => k.Key, StringComparer.Ordinal)
            .Select(k =>
            {
                var had = before.Values.TryGetValue(k, out var old);
                var has = after.Values.TryGetValue(k, out var now);
                var kind = had && has ? (old == now ? null : "changed") : had ? "removed" : "added";
                return kind is null ? null : new RedisChange(k.Db, k.Key, kind, old, now);
            })
            .OfType<RedisChange>()
            .ToList();
    }
}
