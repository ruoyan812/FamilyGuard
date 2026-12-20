using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.DTOs;
using FamilyGuard.Application.Exceptions;
using FamilyGuard.Application.Services;
using FamilyGuard.Domain.Entities;
using FamilyGuard.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FamilyGuard.Tests;

public sealed class PolicyServiceTests
{
    private static (PolicyService svc, AppDbContext db) Create()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        return (new PolicyService(db), db);
    }

    private static SetPolicyRequest Req(string scope, Guid? deviceId, int quota, int version) => new(
        scope, deviceId,
        new PolicyPayloadDto(
            [new TimeWindowDto("18:00", "21:00", [1, 2, 3, 4, 5])],
            quota, ["SystemSettings", "Terminal"], version),
        "sig");

    [Fact]
    public async Task DefaultMode_IsPerDevice()
    {
        var (svc, _) = Create();
        Assert.Equal("per_device", await svc.GetModeAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task SetMode_TogglesAndPersists()
    {
        var (svc, _) = Create();
        var owner = Guid.NewGuid();
        await svc.SetModeAsync(owner, "global");
        Assert.Equal("global", await svc.GetModeAsync(owner));
        await svc.SetModeAsync(owner, "per_device");
        Assert.Equal("per_device", await svc.GetModeAsync(owner));
    }

    [Fact]
    public async Task SetMode_Invalid_Throws()
    {
        var (svc, _) = Create();
        await Assert.ThrowsAsync<ValidationException>(() => svc.SetModeAsync(Guid.NewGuid(), "invalid"));
    }

    [Fact]
    public async Task SetPolicy_VersionsIncrementAndLatestReturned()
    {
        var (svc, _) = Create();
        var owner = Guid.NewGuid();
        var device = Guid.NewGuid();
        var first = await svc.SetPolicyAsync(owner, Req("device", device, 120, 1));
        var second = await svc.SetPolicyAsync(owner, Req("device", device, 90, 2));

        Assert.Equal(1, first.Version);
        Assert.Equal(2, second.Version);
        var latest = await svc.GetPolicyAsync(owner, "device", device);
        Assert.NotNull(latest);
        Assert.Equal(90, latest!.Payload.DailyQuotaMinutes);
    }

    [Fact]
    public async Task SetPolicy_DeviceScopeWithoutDeviceId_Throws()
    {
        var (svc, _) = Create();
        await Assert.ThrowsAsync<ValidationException>(() => svc.SetPolicyAsync(Guid.NewGuid(), Req("device", null, 120, 1)));
    }

    [Fact]
    public async Task SetPolicy_EmptySignature_Throws()
    {
        var (svc, _) = Create();
        var req = Req("global", null, 120, 1) with { Signature = "" };
        await Assert.ThrowsAsync<ValidationException>(() => svc.SetPolicyAsync(Guid.NewGuid(), req));
    }

    [Fact]
    public async Task EffectivePolicy_PerDeviceMode_ReturnsDevicePolicy()
    {
        var (svc, _) = Create();
        var owner = Guid.NewGuid();
        var device = Guid.NewGuid();
        await svc.SetPolicyAsync(owner, Req("global", null, 60, 1));
        await svc.SetPolicyAsync(owner, Req("device", device, 120, 1));

        var effective = await svc.GetEffectivePolicyAsync(owner, device);
        Assert.NotNull(effective);
        Assert.Equal(120, effective!.Payload.DailyQuotaMinutes);
    }

    [Fact]
    public async Task EffectivePolicy_GlobalMode_ReturnsGlobalPolicy()
    {
        var (svc, _) = Create();
        var owner = Guid.NewGuid();
        var device = Guid.NewGuid();
        await svc.SetPolicyAsync(owner, Req("global", null, 60, 1));
        await svc.SetPolicyAsync(owner, Req("device", device, 120, 1));
        await svc.SetModeAsync(owner, "global");

        var effective = await svc.GetEffectivePolicyAsync(owner, device);
        Assert.NotNull(effective);
        Assert.Equal(60, effective!.Payload.DailyQuotaMinutes);
    }

    [Fact]
    public async Task EffectivePolicy_GlobalModeButNoGlobal_FallsBackToDevice()
    {
        var (svc, _) = Create();
        var owner = Guid.NewGuid();
        var device = Guid.NewGuid();
        await svc.SetPolicyAsync(owner, Req("device", device, 120, 1));
        await svc.SetModeAsync(owner, "global");

        var effective = await svc.GetEffectivePolicyAsync(owner, device);
        Assert.Equal(120, effective!.Payload.DailyQuotaMinutes);
    }
}
