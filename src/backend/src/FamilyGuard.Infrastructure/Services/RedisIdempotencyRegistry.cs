using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.Services;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;

namespace FamilyGuard.Infrastructure.Services;

/// <summary>
/// Redis 版幂等注册表：丢弃重复的 (id, nonce)。
///
/// 依赖 Redis 的 SET NX EX 语义，天然跨实例原子——多个后台实例同时收到同一条
/// 消息时，只有第一个实例写入成功，其余被判定为重复并丢弃。
/// 未启用 Redis 时回退到内存实现（单实例部署）。
/// </summary>
public sealed class RedisIdempotencyRegistry(
    IRedisBus bus,
    RedisOptions options,
    ILogger<RedisIdempotencyRegistry> logger) : IIdempotencyRegistry
{
    private readonly RedisOptions _opt = options;
    private readonly TimeSpan _ttl = TimeSpan.FromHours(options.IdempotencyTtlHours);
    private readonly IdempotencyRegistry _fallback = new();

    public bool TryRegister(string id, string nonce)
    {
        if (!bus.IsEnabled) return _fallback.TryRegister(id, nonce);

        var key = $"{_opt.KeyPrefix}:idem:{id}:{nonce}";
        try
        {
            // SET NX：键不存在才写入，返回值即「是否首次」——跨实例原子
            return bus.SetIfNotExistsAsync(key, DateTimeOffset.UtcNow.ToString("O"), _ttl)
                .GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Redis idempotency check failed for {Id}", id);
            // Redis 故障时放行，避免误丢真实消息
            return true;
        }
    }
}
