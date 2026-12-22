using FamilyGuard.Application.Abstractions;

namespace FamilyGuard.Infrastructure.Services;

/// <summary>
/// Redis 客户端抽象。只暴露本项目真正需要的操作，便于单测替换与多实例 backplane。
/// </summary>
public interface IRedisBus
{
    /// <summary>连接字符串；为空表示未启用 Redis（单实例回退）。</summary>
    string? ConnectionString { get; }

    /// <summary>是否已配置可用的 Redis。</summary>
    bool IsEnabled { get; }

    /// <summary>
    /// 原子地写入 key（仅当不存在）。返回 true 表示本次写入成功（可用于幂等去重）。
    /// </summary>
    Task<bool> SetIfNotExistsAsync(string key, string value, TimeSpan expiry, CancellationToken ct = default);

    /// <summary>删除 key。</summary>
    Task<bool> RemoveAsync(string key, CancellationToken ct = default);

    /// <summary>读取 key 的值；不存在返回 null。</summary>
    Task<string?> GetAsync(string key, CancellationToken ct = default);

    /// <summary>刷新 key 的 TTL（用于心跳续期 presence）。</summary>
    Task<bool> RefreshAsync(string key, TimeSpan expiry, CancellationToken ct = default);

    /// <summary>发布消息到频道。</summary>
    Task PublishAsync(string channel, string message, CancellationToken ct = default);

    /// <summary>订阅频道；handler 在收到消息时被调用。</summary>
    Task SubscribeAsync(string channel, Action<string> handler, CancellationToken ct = default);

    /// <summary>
    /// 向有序集合写入成员并刷新 score（用于在线 presence：score = 最近心跳时间）。
    /// </summary>
    Task<bool> SortedSetAddAsync(string key, string member, double score, TimeSpan expiry, CancellationToken ct = default);

    /// <summary>从有序集合移除成员。</summary>
    Task<bool> SortedSetRemoveAsync(string key, string member, CancellationToken ct = default);

    /// <summary>读取有序集合的成员及其 score。</summary>
    Task<IReadOnlyList<KeyValuePair<string, double>>> SortedSetWithScoresAsync(string key, CancellationToken ct = default);
}
