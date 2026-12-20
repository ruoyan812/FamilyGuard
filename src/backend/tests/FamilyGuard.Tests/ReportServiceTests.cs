using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.DTOs;
using FamilyGuard.Application.Services;
using FamilyGuard.Domain.Entities;
using FamilyGuard.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FamilyGuard.Tests;

public sealed class ReportServiceTests
{
    private static (ReportService svc, AppDbContext db) Create()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        return (new ReportService(db), db);
    }

    [Fact]
    public async Task Usage_OnlyReturnsOwnedDevices()
    {
        var (svc, db) = Create();
        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var devA = Guid.NewGuid();
        var devB = Guid.NewGuid();
        db.Devices.AddRange(
            new Device { Id = devA, OwnerId = ownerA, DisplayName = "A", Platform = "windows", Status = "active", CreatedAt = DateTimeOffset.UtcNow },
            new Device { Id = devB, OwnerId = ownerB, DisplayName = "B", Platform = "linux", Status = "active", CreatedAt = DateTimeOffset.UtcNow });
        var date = new DateOnly(2026, 12, 20);
        db.UsageDaily.AddRange(
            new UsageDaily { DeviceId = devA, Date = date, LockedMinutes = 30, UnlockedMinutes = 60, QuotaMinutes = 120 },
            new UsageDaily { DeviceId = devB, Date = date, LockedMinutes = 90, UnlockedMinutes = 10, QuotaMinutes = 120 });
        await db.SaveChangesAsync();

        var report = await svc.UsageAsync(ownerA, null, date, date);
        Assert.Single(report);
        Assert.Equal(devA, report[0].DeviceId);
        Assert.Equal(30, report[0].LockedMinutes);
    }

    [Fact]
    public async Task Usage_ChildCannotSee_OtherOwnerFiltered()
    {
        var (svc, db) = Create();
        var owner = Guid.NewGuid();
        var dev = Guid.NewGuid();
        db.Devices.Add(new Device { Id = dev, OwnerId = owner, DisplayName = "x", Platform = "windows", Status = "active", CreatedAt = DateTimeOffset.UtcNow });
        db.UsageDaily.Add(new UsageDaily { DeviceId = dev, Date = new DateOnly(2026, 12, 20), LockedMinutes = 5 });
        await db.SaveChangesAsync();

        var report = await svc.UsageAsync(Guid.NewGuid(), null, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));
        Assert.Empty(report);
    }

    [Fact]
    public async Task Audit_IsOwnerScopedAndOrderedDesc()
    {
        var (svc, db) = Create();
        var owner = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        db.AuditEvents.AddRange(
            new AuditEvent { OwnerId = owner, EventType = "locked", Actor = "child", OccurredAt = now.AddMinutes(-10), CreatedAt = now },
            new AuditEvent { OwnerId = owner, EventType = "unlocked", Actor = "parent", OccurredAt = now.AddMinutes(-5), CreatedAt = now },
            new AuditEvent { OwnerId = Guid.NewGuid(), EventType = "locked", Actor = "child", OccurredAt = now, CreatedAt = now });
        await db.SaveChangesAsync();

        var page = await svc.QueryAuditAsync(owner, new AuditQuery(null, null, null, null, 50));
        Assert.Equal(2, page.Items.Count);
        Assert.Equal("unlocked", page.Items[0].EventType);
    }

    [Fact]
    public async Task Audit_PaginationReturnsCursor()
    {
        var (svc, db) = Create();
        var owner = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        for (var i = 0; i < 5; i++)
            db.AuditEvents.Add(new AuditEvent { OwnerId = owner, EventType = "locked", Actor = "child", OccurredAt = now.AddMinutes(-i), CreatedAt = now });
        await db.SaveChangesAsync();

        var page = await svc.QueryAuditAsync(owner, new AuditQuery(null, null, null, null, 2));
        Assert.Equal(2, page.Items.Count);
        Assert.NotNull(page.NextCursor);

        var page2 = await svc.QueryAuditAsync(owner, new AuditQuery(null, null, null, page.NextCursor, 2));
        Assert.Equal(2, page2.Items.Count);
        Assert.True(page2.Items[0].OccurredAt < page.Items[^1].OccurredAt);
    }
}
