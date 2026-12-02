using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace EbayManager.Api.Common.Health;

public class RedisHealthCheck : IHealthCheck
{
    private readonly IServiceProvider _services;

    public RedisHealthCheck(IServiceProvider services)
    {
        _services = services;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var redis = _services.GetService<IConnectionMultiplexer>();
        if (redis is null)
        {
            return HealthCheckResult.Degraded("Redis is not configured.");
        }

        try
        {
            var pong = await redis.GetDatabase().PingAsync();
            return HealthCheckResult.Healthy($"Redis ping {pong.TotalMilliseconds:0}ms");
        }
        catch (Exception)
        {
            return HealthCheckResult.Unhealthy("Redis is not reachable.");
        }
    }
}
