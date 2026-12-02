using System.Text.Json;
using StackExchange.Redis;

namespace EbayManager.Api.Common.Cache;

public class RedisOAuthStateStore : IOauthStateStore
{
    private readonly IConnectionMultiplexer _redis;

    public RedisOAuthStateStore(IConnectionMultiplexer redis)
    {
        _redis = redis;
    }

    public async Task SaveAsync(string state, OAuthStatePayload payload, TimeSpan ttl, CancellationToken cancellationToken)
    {
        var db = _redis.GetDatabase();
        await db.StringSetAsync(Key(state), JsonSerializer.Serialize(payload), ttl);
    }

    public async Task<OAuthStatePayload?> ConsumeAsync(string state, CancellationToken cancellationToken)
    {
        var db = _redis.GetDatabase();
        var value = await db.StringGetDeleteAsync(Key(state));
        if (value.IsNullOrEmpty)
        {
            return null;
        }

        return JsonSerializer.Deserialize<OAuthStatePayload>((string)value!);
    }

    private static RedisKey Key(string state) => $"ebay:oauth-state:{state}";
}
