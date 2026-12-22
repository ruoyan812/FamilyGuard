using FamilyGuard.Application.Abstractions;
using FamilyGuard.Infrastructure.Services;

namespace FamilyGuard.Api.HostedServices;

/// <summary>
/// 多实例部署下的在线状态刷新器：定期从 Redis 拉取 presence，刷新本机缓存。
/// 单实例部署（未启用 Redis）时不做任何事。
/// </summary>
public sealed class PresenceRefreshService(
    IConnectionRegistry registry,
    ILogger<PresenceRefreshService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (registry is not RedisConnectionRegistry redis) return;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await redis.RefreshPresenceCacheAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Presence refresh failed");
            }

            try { await Task.Delay(Interval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
