namespace FamilyGuard.Infrastructure.Services;

/// <summary>
/// Redis 相关配置（对应 appsettings 的 "Redis" 节与 ConnectionStrings:Redis）。
/// </summary>
public sealed class RedisOptions
{
    public const string SectionName = "Redis";

    /// <summary>Redis 连接串；为空表示单实例部署，不启用 backplane。</summary>
    public string? ConnectionString { get; set; }

    /// <summary>跨实例消息频道名。</summary>
    public string Channel { get; set; } = "familyguard:bus";

    /// <summary>幂等去重键的 TTL。</summary>
    public int IdempotencyTtlHours { get; set; } = 24;

    /// <summary>设备在线 presence 的 TTL（秒），应略大于心跳间隔的 3 倍。</summary>
    public int PresenceTtlSeconds { get; set; } = 120;

    /// <summary>频道前缀，便于多环境共用一个 Redis 实例时隔离。</summary>
    public string KeyPrefix { get; set; } = "fg";
}
