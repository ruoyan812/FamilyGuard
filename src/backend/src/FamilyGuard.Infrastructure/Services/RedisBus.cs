using System.Text.Json;
using StackExchange.Redis;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FamilyGuard.Infrastructure.Services;

/// <summary>
/// 基于 StackExchange.Redis 的 <see cref="IRedisBus"/> 实现。
/// 未配置连接串时 <see cref="IsEnabled"/> 为 false，调用方应回退到单实例内存实现。
/// </summary>
public sealed class RedisBus : IRedisBus, IAsyncDisposable
{
    private readonly RedisOptions _opt;
    private readonly ILogger<RedisBus> logger;
    private readonly Lazy<Task<IConnectionMultiplexer>> _conn;

    public RedisBus(RedisOptions options, ILogger<RedisBus> logger)
    {
        _opt = options;
        this.logger = logger;
        _conn = new Lazy<Task<IConnectionMultiplexer>>(
            () => ConnectAsync(_opt.ConnectionString!),
            LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public string? ConnectionString => _opt.ConnectionString;

    public bool IsEnabled => !string.IsNullOrWhiteSpace(_opt.ConnectionString);

    private static async Task<IConnectionMultiplexer> ConnectAsync(string connectionString)
    {
        var config = ConfigurationOptions.Parse(connectionString);
        config.AbortOnConnectFail = false; // Redis 短暂不可用时不阻断 API 启动
        config.ConnectRetry = 3;
        return await ConnectionMultiplexer.ConnectAsync(config);
    }

    private async Task<IDatabase> DbAsync() => (await _conn.Value).GetDatabase();

    public async Task<bool> SetIfNotExistsAsync(string key, string value, TimeSpan expiry, CancellationToken ct = default)
    {
        if (!IsEnabled) return true; // 未启用 Redis：不做跨实例去重
        try
        {
            return await (await DbAsync()).StringSetAsync(key, value, expiry, When.NotExists);
        }
        catch (RedisException ex)
        {
            logger.LogError(ex, "Redis SetIfNotExists failed for {Key}", key);
            return true; // 故障时放行，避免 Redis 抖动导致消息被误丢
        }
    }

    public async Task<bool> RemoveAsync(string key, CancellationToken ct = default)
    {
        if (!IsEnabled) return false;
        try { return await (await DbAsync()).KeyDeleteAsync(key); }
        catch (RedisException ex)
        {
            logger.LogError(ex, "Redis Remove failed for {Key}", key);
            return false;
        }
    }

    public async Task<string?> GetAsync(string key, CancellationToken ct = default)
    {
        if (!IsEnabled) return null;
        try { return await (await DbAsync()).StringGetAsync(key); }
        catch (RedisException ex)
        {
            logger.LogError(ex, "Redis Get failed for {Key}", key);
            return null;
        }
    }

    public async Task<bool> RefreshAsync(string key, TimeSpan expiry, CancellationToken ct = default)
    {
        if (!IsEnabled) return false;
        try { return await (await DbAsync()).KeyExpireAsync(key, expiry); }
        catch (RedisException ex)
        {
            logger.LogError(ex, "Redis Refresh failed for {Key}", key);
            return false;
        }
    }

    public async Task PublishAsync(string channel, string message, CancellationToken ct = default)
    {
        if (!IsEnabled) return;
        try
        {
            var sub = _conn.Value.GetAwaiter().GetResult().GetSubscriber();
            await sub.PublishAsync(RedisChannel.Literal(channel), message);
        }
        catch (RedisException ex)
        {
            logger.LogError(ex, "Redis Publish failed on {Channel}", channel);
        }
    }

    public async Task SubscribeAsync(string channel, Action<string> handler, CancellationToken ct = default)
    {
        if (!IsEnabled) return;
        try
        {
            var sub = _conn.Value.GetAwaiter().GetResult().GetSubscriber();
            await sub.SubscribeAsync(RedisChannel.Literal(channel), (_, msg) =>
            {
                try { handler(msg!); } catch (Exception ex) { logger.LogError(ex, "Redis handler failed on {Channel}", channel); }
            });
        }
        catch (RedisException ex)
        {
            logger.LogError(ex, "Redis Subscribe failed on {Channel}", channel);
        }
    }

    public async Task<bool> SortedSetAddAsync(string key, string member, double score, TimeSpan expiry, CancellationToken ct = default)
    {
        if (!IsEnabled) return false;
        try
        {
            var db = await DbAsync();
            await db.SortedSetAddAsync(key, member, score);
            await db.KeyExpireAsync(key, expiry);
            return true;
        }
        catch (RedisException ex)
        {
            logger.LogError(ex, "Redis SortedSetAdd failed for {Key}", key);
            return false;
        }
    }

    public async Task<bool> SortedSetRemoveAsync(string key, string member, CancellationToken ct = default)
    {
        if (!IsEnabled) return false;
        try { return await (await DbAsync()).SortedSetRemoveAsync(key, member); }
        catch (RedisException ex)
        {
            logger.LogError(ex, "Redis SortedSetRemove failed for {Key}", key);
            return false;
        }
    }

    public async Task<IReadOnlyList<KeyValuePair<string, double>>> SortedSetWithScoresAsync(string key, CancellationToken ct = default)
    {
        if (!IsEnabled) return [];
        try
        {
            var entries = await (await DbAsync()).SortedSetRangeByScoreWithScoresAsync(key);
            return entries.Select(e => new KeyValuePair<string, double>(e.Element!, e.Score)).ToList();
        }
        catch (RedisException ex)
        {
            logger.LogError(ex, "Redis SortedSetWithScores failed for {Key}", key);
            return [];
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_conn.IsValueCreated)
        {
            var mux = await _conn.Value;
            await mux.CloseAsync();
            mux.Dispose();
        }
    }}
