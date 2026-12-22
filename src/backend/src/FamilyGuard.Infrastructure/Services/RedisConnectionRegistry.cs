using System.Collections.Concurrent;
using System.Text.Json;
using FamilyGuard.Application.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;

namespace FamilyGuard.Infrastructure.Services;

/// <summary>
/// 多实例连接注册表。
///
/// 发送委托（WebSocket 句柄）无法跨进程共享，因此：
/// - **本机连接**保存在内存字典里（谁持有连接谁负责投递）；
/// - **跨实例投递**通过 Redis 频道广播：任一实例发起下发 → 广播 → 所有实例收到后，
///   只投递给「本机确实持有该设备连接」的实例，避免重复送达；
/// - **在线状态**用 Redis 有序集合（member=deviceId, score=最近心跳时间），
///   由心跳续期，超过 TTL 视为离线；进程崩溃后不会留下幽灵在线。
/// </summary>
public sealed class RedisConnectionRegistry(
    IRedisBus bus,
    RedisOptions options,
    ILogger<RedisConnectionRegistry> logger) : IConnectionRegistry
{
    private readonly RedisOptions _opt = options;
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, Func<string, Task>>> _agents = new();
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, Func<string, Task>>> _parents = new();
    private readonly Func<string, Task> _noop = _ => Task.CompletedTask;

    public void RegisterAgent(Guid deviceId, string connectionId, Func<string, Task> sender)
    {
        var conns = _agents.GetOrAdd(deviceId, _ => new());
        conns[connectionId] = sender;
        _ = MarkPresenceAsync(deviceId);
    }

    public void RegisterAgent(Guid deviceId, string connectionId) => RegisterAgent(deviceId, connectionId, _noop);
    public void RegisterParent(Guid ownerId, string connectionId) => RegisterParent(ownerId, connectionId, _noop);

    public void RegisterParent(Guid ownerId, string connectionId, Func<string, Task> sender)
    {
        var conns = _parents.GetOrAdd(ownerId, _ => new());
        conns[connectionId] = sender;
    }

    public void UnregisterAgent(Guid deviceId, string connectionId)
    {
        if (_agents.TryGetValue(deviceId, out var conns))
        {
            conns.TryRemove(connectionId, out _);
            if (conns.IsEmpty)
            {
                _agents.TryRemove(deviceId, out _);
                _ = ClearPresenceAsync(deviceId);
            }
        }
    }

    public void UnregisterParent(Guid ownerId, string connectionId)
    {
        if (_parents.TryGetValue(ownerId, out var conns))
        {
            conns.TryRemove(connectionId, out _);
            if (conns.IsEmpty) _parents.TryRemove(ownerId, out _);
        }
    }

    /// <summary>
    /// 设备是否在线。未启用 Redis 时看本机连接；启用后以 Redis presence 为准。
    /// </summary>
    public bool IsOnline(Guid deviceId)
    {
        if (!bus.IsEnabled)
            return _agents.TryGetValue(deviceId, out var conns) && !conns.IsEmpty;

        // presence 以心跳 score 判定新鲜度；Redis 查询是异步的，
        // 这里用本机缓存（由心跳与广播回调刷新），避免在同步接口里阻塞。
        return _presence.TryGetValue(deviceId, out var online) && online;
    }

    public async Task SendToAgentAsync(Guid deviceId, Envelope envelope)
    {
        var msg = JsonSerializer.Serialize(envelope);

        // 1) 先投递给本机持有的连接
        await DeliverLocalAsync(_agents, deviceId, msg);

        // 2) 广播给其它实例（订阅端只投递给各自本机的连接）
        if (bus.IsEnabled)
        {
            await bus.PublishAsync(_opt.Channel, JsonSerializer.Serialize(new BusMessage(
                "agent", deviceId.ToString(), msg)));
        }
    }

    public async Task BroadcastToParentsAsync(Guid ownerId, Envelope envelope)
    {
        var msg = JsonSerializer.Serialize(envelope);
        await DeliverLocalAsync(_parents, ownerId, msg);

        if (bus.IsEnabled)
        {
            await bus.PublishAsync(_opt.Channel, JsonSerializer.Serialize(new BusMessage(
                "parent", ownerId.ToString(), msg)));
        }
    }

    /// <summary>心跳续期 presence：刷新 score，使设备保持在线。</summary>
    public async Task TouchPresenceAsync(Guid deviceId, CancellationToken ct = default)
    {
        if (!bus.IsEnabled) return;
        try
        {
            await bus.SortedSetAddAsync(PresenceKey(), deviceId.ToString(),
                DateTimeOffset.UtcNow.ToUnixTimeSeconds(), TimeSpan.FromSeconds(_opt.PresenceTtlSeconds), ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to touch presence for {DeviceId}", deviceId);
        }
    }

    /// <summary>订阅频道，把跨实例消息投递给本机连接。</summary>
    public async Task StartAsync(CancellationToken ct = default)
    {
        if (!bus.IsEnabled) return;

        await bus.SubscribeAsync(_opt.Channel, raw =>
        {
            BusMessage? m;
            try { m = JsonSerializer.Deserialize<BusMessage>(raw); }
            catch (JsonException) { return; }
            if (m is null) return;

            var id = Guid.TryParse(m.Target, out var parsed) ? parsed : Guid.Empty;
            if (id == Guid.Empty) return;

            if (m.Kind == "agent")
            {
                // 本机确实持有该设备连接时才投递（避免其它实例收到后空转）
                if (_agents.TryGetValue(id, out var conns) && !conns.IsEmpty)
                    _ = DeliverLocalAsync(_agents, id, m.Payload);
            }
            else if (m.Kind == "parent")
            {
                if (_parents.TryGetValue(id, out var conns) && !conns.IsEmpty)
                    _ = DeliverLocalAsync(_parents, id, m.Payload);
            }
        }, ct);

        // 启动时拉一次 presence，填充本机缓存
        await RefreshPresenceCacheAsync(ct);
    }

    /// <summary>刷新本机 presence 缓存（按 score 新鲜度判定在线）。</summary>
    public async Task RefreshPresenceCacheAsync(CancellationToken ct = default)
    {
        if (!bus.IsEnabled) return;
        try
        {
            var entries = await bus.SortedSetWithScoresAsync(PresenceKey(), ct);
            var cutoff = DateTimeOffset.UtcNow.AddSeconds(-_opt.PresenceTtlSeconds).ToUnixTimeSeconds();
            var fresh = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in entries)
            {
                if (e.Value >= cutoff) fresh.Add(e.Key);
            }

            // 清掉不再在线的设备
            foreach (var known in _presence.Keys.ToList())
            {
                if (!fresh.Contains(known.ToString())) _presence.TryRemove(known, out _);
            }
            foreach (var id in fresh)
            {
                if (Guid.TryParse(id, out var guid)) _presence[guid] = true;
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to refresh presence cache");
        }
    }

    private async Task DeliverLocalAsync(
        ConcurrentDictionary<Guid, ConcurrentDictionary<string, Func<string, Task>>> map,
        Guid key, string msg)
    {
        if (!map.TryGetValue(key, out var conns)) return;
        await Task.WhenAll(conns.Values.Select(s => SafeSend(s, msg)));
    }

    private static async Task SafeSend(Func<string, Task> sender, string msg)
    {
        try { await sender(msg); } catch { /* 连接断开时忽略，由 handler 清理 */ }
    }

    private string PresenceKey() => $"{_opt.KeyPrefix}:presence:agents";

    /// <summary>本机 presence 缓存：IsOnline 是同步接口，用缓存避免阻塞。</summary>
    private readonly ConcurrentDictionary<Guid, bool> _presence = new();

    private async Task MarkPresenceAsync(Guid deviceId)
    {
        if (!bus.IsEnabled) return;
        try
        {
            await bus.SortedSetAddAsync(PresenceKey(), deviceId.ToString(),
                DateTimeOffset.UtcNow.ToUnixTimeSeconds(), TimeSpan.FromSeconds(_opt.PresenceTtlSeconds));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to mark presence for {DeviceId}", deviceId);
        }
    }

    private async Task ClearPresenceAsync(Guid deviceId)
    {
        if (!bus.IsEnabled) return;
        try { await bus.SortedSetRemoveAsync(PresenceKey(), deviceId.ToString()); }
        catch (Exception ex) { logger.LogError(ex, "Failed to clear presence for {DeviceId}", deviceId); }
    }

    /// <summary>跨实例消息信封。</summary>
    private sealed record BusMessage(string Kind, string Target, string Payload);
}
