using FamilyGuard.Application.Abstractions;
using FamilyGuard.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FamilyGuard.Tests;

/// <summary>
/// A6：Redis backplane 的多实例行为验证。
/// 两个 RedisConnectionRegistry 共享一个 FakeRedisBus = 两台后台实例。
/// </summary>
public sealed class RedisBackplaneTests
{
    private static (RedisConnectionRegistry registry, FakeRedisBus bus) Create(FakeRedisBus? bus = null)
    {
        var shared = bus ?? new FakeRedisBus();
        var opt = new RedisOptions
        {
            ConnectionString = "fake://memory",
            Channel = "familyguard:bus",
            PresenceTtlSeconds = 120,
            KeyPrefix = "fg"
        };
        var logger = NullLogger<RedisConnectionRegistry>.Instance;
        return (new RedisConnectionRegistry(shared, opt, logger), shared);
    }

    [Fact]
    public async Task CrossInstance_SendToAgent_ReachesOwnerInstance()
    {
        var bus = new FakeRedisBus();
        var (instanceA, _) = Create(bus);
        var (instanceB, _) = Create(bus);
        await instanceA.StartAsync();
        await instanceB.StartAsync();

        var device = Guid.NewGuid();
        var receivedOnB = new List<string>();
        var receivedOnA = new List<string>();

        // 设备连在实例 B 上；实例 A 发起下发
        instanceB.RegisterAgent(device, "conn-b", msg => { receivedOnB.Add(msg); return Task.CompletedTask; });
        instanceA.RegisterAgent(Guid.NewGuid(), "conn-a", msg => { receivedOnA.Add(msg); return Task.CompletedTask; });

        await instanceA.SendToAgentAsync(device, new Envelope { Type = "command.remote_unlock", Nonce = "n" });

        // 跨实例投递成功：只有持有该设备连接的实例收到
        Assert.Single(receivedOnB);
        Assert.Contains("command.remote_unlock", receivedOnB[0]);
        Assert.Empty(receivedOnA);
    }

    [Fact]
    public async Task CrossInstance_BroadcastToParents_ReachesOwnerInstance()
    {
        var bus = new FakeRedisBus();
        var (instanceA, _) = Create(bus);
        var (instanceB, _) = Create(bus);
        await instanceA.StartAsync();
        await instanceB.StartAsync();

        var owner = Guid.NewGuid();
        var received = new List<string>();
        instanceB.RegisterParent(owner, "p-b", msg => { received.Add(msg); return Task.CompletedTask; });

        await instanceA.BroadcastToParentsAsync(owner, new Envelope { Type = "state.locked", Nonce = "n" });

        Assert.Single(received);
        Assert.Contains("state.locked", received[0]);
    }

    [Fact]
    public async Task LocalDelivery_StillWorksWithoutRedis()
    {
        var bus = new FakeRedisBus { IsEnabled = false };
        var (registry, _) = Create(bus);
        var device = Guid.NewGuid();
        var received = new List<string>();
        registry.RegisterAgent(device, "c1", msg => { received.Add(msg); return Task.CompletedTask; });

        await registry.SendToAgentAsync(device, new Envelope { Type = "command.lock", Nonce = "n" });

        Assert.Single(received);
    }

    [Fact]
    public async Task IsOnline_UsesSharedPresence()
    {
        var bus = new FakeRedisBus();
        var (instanceA, _) = Create(bus);
        var (instanceB, _) = Create(bus);
        await instanceB.StartAsync();

        var device = Guid.NewGuid();
        instanceB.RegisterAgent(device, "conn-b", _ => Task.CompletedTask);

        // 实例 B 有连接，但实例 A 的缓存要靠 presence 刷新同步
        await instanceA.RefreshPresenceCacheAsync();
        Assert.True(instanceA.IsOnline(device));

        // 连接断开后移除 presence
        instanceB.UnregisterAgent(device, "conn-b");
        await instanceA.RefreshPresenceCacheAsync();
        Assert.False(instanceA.IsOnline(device));
    }

    [Fact]
    public async Task RedisIdempotency_DuplicateDroppedAcrossInstances()
    {
        var bus = new FakeRedisBus();
        var opt = new RedisOptions { ConnectionString = "fake://memory", KeyPrefix = "fg" };
        var logger = NullLogger<RedisIdempotencyRegistry>.Instance;
        var a = new RedisIdempotencyRegistry(bus, opt, logger);
        var b = new RedisIdempotencyRegistry(bus, opt, logger);

        Assert.True(a.TryRegister("id1", "n1"));
        // 另一实例看到同一条消息 → 判为重复
        Assert.False(b.TryRegister("id1", "n1"));
        // 不同 nonce 不算重复
        Assert.True(b.TryRegister("id1", "n2"));
    }

    [Fact]
    public async Task RedisIdempotency_FallsBackToMemoryWhenDisabled()
    {
        var bus = new FakeRedisBus { IsEnabled = false };
        var opt = new RedisOptions { ConnectionString = "", KeyPrefix = "fg" };
        var logger = NullLogger<RedisIdempotencyRegistry>.Instance;
        var reg = new RedisIdempotencyRegistry(bus, opt, logger);

        Assert.True(reg.TryRegister("id1", "n1"));
        Assert.False(reg.TryRegister("id1", "n1"));
    }

    [Fact]
    public async Task RedisIdempotency_RedisFailure_DoesNotDropMessages()
    {
        var bus = new FakeRedisBus { FailAll = true };
        var opt = new RedisOptions { ConnectionString = "fake://memory", KeyPrefix = "fg" };
        var logger = NullLogger<RedisIdempotencyRegistry>.Instance;
        var reg = new RedisIdempotencyRegistry(bus, opt, logger);

        // Redis 故障时放行，避免误丢真实消息
        Assert.True(reg.TryRegister("id1", "n1"));
    }
}
