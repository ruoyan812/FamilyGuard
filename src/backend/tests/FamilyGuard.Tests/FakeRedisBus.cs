using System.Collections.Concurrent;
using FamilyGuard.Infrastructure.Services;

namespace FamilyGuard.Tests;

/// <summary>
/// 内存版 IRedisBus，用于单测多实例 backplane 行为：
/// 两个注册表实例共享同一个 FakeRedisBus，即可模拟两台后台实例。
/// </summary>
public sealed class FakeRedisBus : IRedisBus
{
    private readonly ConcurrentDictionary<string, string> _values = new();
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, double>> _sorted = new();
    private readonly ConcurrentDictionary<string, List<Action<string>>> _subscribers = new();

    public string? ConnectionString => "fake://memory";

    public bool IsEnabled { get; set; } = true;

    /// <summary>模拟 Redis 故障：所有操作抛异常。</summary>
    public bool FailAll { get; set; }

    public Task<bool> SetIfNotExistsAsync(string key, string value, TimeSpan expiry, CancellationToken ct = default)
    {
        if (FailAll) throw new InvalidOperationException("redis down");
        return Task.FromResult(_values.TryAdd(key, value));
    }

    public Task<bool> RemoveAsync(string key, CancellationToken ct = default)
    {
        if (FailAll) throw new InvalidOperationException("redis down");
        return Task.FromResult(_values.TryRemove(key, out _));
    }

    public Task<string?> GetAsync(string key, CancellationToken ct = default)
    {
        if (FailAll) throw new InvalidOperationException("redis down");
        return Task.FromResult(_values.TryGetValue(key, out var v) ? v : null);
    }

    public Task<bool> RefreshAsync(string key, TimeSpan expiry, CancellationToken ct = default)
    {
        if (FailAll) throw new InvalidOperationException("redis down");
        return Task.FromResult(_values.ContainsKey(key));
    }

    public Task PublishAsync(string channel, string message, CancellationToken ct = default)
    {
        if (FailAll) throw new InvalidOperationException("redis down");
        if (_subscribers.TryGetValue(channel, out var handlers))
            foreach (var h in handlers.ToList()) h(message);
        return Task.CompletedTask;
    }

    public Task SubscribeAsync(string channel, Action<string> handler, CancellationToken ct = default)
    {
        if (FailAll) throw new InvalidOperationException("redis down");
        _subscribers.GetOrAdd(channel, _ => new()).Add(handler);
        return Task.CompletedTask;
    }

    public Task<bool> SortedSetAddAsync(string key, string member, double score, TimeSpan expiry, CancellationToken ct = default)
    {
        if (FailAll) throw new InvalidOperationException("redis down");
        _sorted.GetOrAdd(key, _ => new())[member] = score;
        return Task.FromResult(true);
    }

    public Task<bool> SortedSetRemoveAsync(string key, string member, CancellationToken ct = default)
    {
        if (FailAll) throw new InvalidOperationException("redis down");
        if (_sorted.TryGetValue(key, out var set)) set.TryRemove(member, out _);
        return Task.FromResult(true);
    }

    public Task<IReadOnlyList<KeyValuePair<string, double>>> SortedSetWithScoresAsync(string key, CancellationToken ct = default)
    {
        if (FailAll) throw new InvalidOperationException("redis down");
        if (!_sorted.TryGetValue(key, out var set)) return Task.FromResult<IReadOnlyList<KeyValuePair<string, double>>>([]);
        var list = set.Select(kv => new KeyValuePair<string, double>(kv.Key, kv.Value)).ToList();
        return Task.FromResult<IReadOnlyList<KeyValuePair<string, double>>>(list);
    }
}
