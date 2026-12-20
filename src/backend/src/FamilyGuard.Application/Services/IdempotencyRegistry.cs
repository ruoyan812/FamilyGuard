using System.Collections.Concurrent;
using FamilyGuard.Application.Abstractions;

namespace FamilyGuard.Application.Services;

/// <summary>
/// 内存幂等注册表，TTL 24h。单实例 V1 足够；多实例部署时替换为 Redis。
/// </summary>
public sealed class IdempotencyRegistry(TimeSpan? ttl = null) : IIdempotencyRegistry
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _seen = new();
    private readonly TimeSpan _ttl = ttl ?? TimeSpan.FromHours(24);

    public bool TryRegister(string id, string nonce)
    {
        var key = $"{id}:{nonce}";
        var now = DateTimeOffset.UtcNow;
        foreach (var kv in _seen)
            if (kv.Value < now) _seen.TryRemove(kv.Key, out _);
        return _seen.TryAdd(key, now.Add(_ttl));
    }
}
