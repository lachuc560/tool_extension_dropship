using System.Collections.Concurrent;
using System.Text.Json;

namespace EbayManager.Api.Common.Cache;

public class MemoryOAuthStateStore : IOauthStateStore
{
    private readonly ConcurrentDictionary<string, (string Json, DateTimeOffset ExpiresAt)> _states = new();

    public Task SaveAsync(string state, OAuthStatePayload payload, TimeSpan ttl, CancellationToken cancellationToken)
    {
        var expiresAt = ttl < TimeSpan.Zero
            ? DateTimeOffset.UtcNow.AddMilliseconds(-1)
            : DateTimeOffset.UtcNow.Add(ttl);
        _states[state] = (JsonSerializer.Serialize(payload), expiresAt);
        // Dọn state hết hạn chưa bao giờ được dùng, tránh dictionary lớn dần khi chạy lâu.
        var now = DateTimeOffset.UtcNow;
        foreach (var expired in _states.Where(pair => pair.Value.ExpiresAt < now).Select(pair => pair.Key).ToList())
        {
            _states.TryRemove(expired, out _);
        }

        return Task.CompletedTask;
    }

    public Task<OAuthStatePayload?> ConsumeAsync(string state, CancellationToken cancellationToken)
    {
        if (!_states.TryRemove(state, out var entry))
        {
            return Task.FromResult<OAuthStatePayload?>(null);
        }

        if (entry.ExpiresAt < DateTimeOffset.UtcNow)
        {
            return Task.FromResult<OAuthStatePayload?>(null);
        }

        return Task.FromResult<OAuthStatePayload?>(JsonSerializer.Deserialize<OAuthStatePayload>(entry.Json));
    }
}
