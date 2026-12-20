using System.Collections.Concurrent;
using System.Text.Json;
using FamilyGuard.Application.Abstractions;

namespace FamilyGuard.Infrastructure.Services;

/// <summary>
/// 单实例内存连接注册表。每个连接关联一个发送委托（由 WebSocket handler 提供），
/// 便于测试与替换；多实例部署时改为 Redis backplane。
/// </summary>
public sealed class ConnectionRegistry : IConnectionRegistry
{
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, Func<string, Task>>> _agents = new();
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, Func<string, Task>>> _parents = new();
    private readonly Func<string, Task> _noop = _ => Task.CompletedTask;

    public void RegisterAgent(Guid deviceId, string connectionId, Func<string, Task> sender)
    {
        var conns = _agents.GetOrAdd(deviceId, _ => new());
        conns[connectionId] = sender;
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
            if (conns.IsEmpty) _agents.TryRemove(deviceId, out _);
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

    public bool IsOnline(Guid deviceId) => _agents.TryGetValue(deviceId, out var conns) && !conns.IsEmpty;

    public Task SendToAgentAsync(Guid deviceId, Envelope envelope)
    {
        if (!_agents.TryGetValue(deviceId, out var conns)) return Task.CompletedTask;
        var msg = JsonSerializer.Serialize(envelope);
        return Task.WhenAll(conns.Values.Select(s => SafeSend(s, msg)));
    }

    public Task BroadcastToParentsAsync(Guid ownerId, Envelope envelope)
    {
        if (!_parents.TryGetValue(ownerId, out var conns)) return Task.CompletedTask;
        var msg = JsonSerializer.Serialize(envelope);
        return Task.WhenAll(conns.Values.Select(s => SafeSend(s, msg)));
    }

    private static async Task SafeSend(Func<string, Task> sender, string msg)
    {
        try { await sender(msg); } catch { /* 连接断开时忽略，由 handler 清理 */ }
    }
}
