using System.Text.Json;
using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.DTOs;
using FamilyGuard.Application.Exceptions;
using FamilyGuard.Application.Options;
using FamilyGuard.Application.Services;
using FamilyGuard.Domain.Entities;
using FamilyGuard.Infrastructure.Persistence;
using FamilyGuard.Infrastructure.Services;
using FamilyGuard.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace FamilyGuard.Tests;

public sealed class RealtimeTests
{
    [Fact]
    public void Idempotency_DuplicateDropped()
    {
        var reg = new IdempotencyRegistry();
        Assert.True(reg.TryRegister("id1", "n1"));
        Assert.False(reg.TryRegister("id1", "n1"));
        Assert.True(reg.TryRegister("id1", "n2"));
    }

    [Fact]
    public async Task ConnectionRegistry_TracksOnlineAndDelivers()
    {
        var reg = new ConnectionRegistry();
        var device = Guid.NewGuid();
        var received = new List<string>();
        Assert.False(reg.IsOnline(device));

        reg.RegisterAgent(device, "c1", msg => { received.Add(msg); return Task.CompletedTask; });
        Assert.True(reg.IsOnline(device));

        await reg.SendToAgentAsync(device, new Envelope { Type = "command.remote_unlock", Nonce = "n" });
        Assert.Single(received);
        Assert.Contains("command.remote_unlock", received[0]);

        reg.UnregisterAgent(device, "c1");
        Assert.False(reg.IsOnline(device));
    }

    [Fact]
    public async Task AuditService_RecordsEvent()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var audit = new AuditService(db);
        await audit.RecordAsync(Guid.NewGuid(), Guid.NewGuid(), "remote_unlock", "parent", new { reason = "test" });
        Assert.Single(db.AuditEvents);
        Assert.Equal("remote_unlock", db.AuditEvents.First().EventType);
    }

    private static (CommandService svc, AppDbContext db, ConnectionRegistry conn) CreateCommandService()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var opt = Options.Create(new AuthOptions
        {
            MasterKey = Convert.ToBase64String(Enumerable.Range(33, 32).Select(i => (byte)i).ToArray())
        });
        var signing = new SessionSigningService(db, opt);
        var conn = new ConnectionRegistry();
        var audit = new AuditService(db);
        return (new CommandService(db, conn, signing, audit), db, conn);
    }

    [Fact]
    public async Task RemoteUnlock_SignsPayloadAndAudits()
    {
        var (svc, db, conn) = CreateCommandService();
        var owner = Guid.NewGuid();
        var device = Guid.NewGuid();
        db.Devices.Add(new Device { Id = device, OwnerId = owner, Platform = "windows", Status = "active", DisplayName = "x", CreatedAt = DateTimeOffset.UtcNow });
        var (priv, pub) = Signing.GenerateKeyPair();
        var sessionId = Guid.NewGuid();
        var masterKey = Enumerable.Range(33, 32).Select(i => (byte)i).ToArray();
        db.Sessions.Add(new Session
        {
            Id = sessionId, AccountId = owner, SigningKey = Convert.FromBase64String(
                AesGcmCipher.Encrypt(priv, masterKey, sessionId.ToString())),
            RefreshTokenHash = "x", ExpiresAt = DateTimeOffset.UtcNow.AddDays(1), CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        var session = db.Sessions.First();

        var received = new List<string>();
        conn.RegisterAgent(device, "c", msg => { received.Add(msg); return Task.CompletedTask; });

        var ack = await svc.RemoteUnlockAsync(owner, session.Id, device, "test");

        Assert.Equal("accepted", ack.Status);
        Assert.Single(received);
        using var json = JsonDocument.Parse(received[0]);
        var payload = json.RootElement.GetProperty("payload");
        var signature = payload.GetProperty("signature").GetString()!;
        var ts = payload.GetProperty("timestampMs").GetInt64();
        var nonce = json.RootElement.GetProperty("nonce").GetString()!;
        var input = Signing.CommandSigningInput(device, "remote_unlock", ts, nonce);
        using var pubKey = Signing.LoadPublicKey(pub);
        Assert.True(Signing.Verify(pubKey, input, signature));
        Assert.Contains(db.AuditEvents, a => a.EventType == "remote_unlock");
    }

    [Fact]
    public async Task RemoteUnlock_NotOwnedDevice_Throws()
    {
        var (svc, _, _) = CreateCommandService();
        await Assert.ThrowsAsync<NotFoundException>(() =>
            svc.RemoteUnlockAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "test"));
    }

    [Fact]
    public async Task Lock_InvalidDuration_Throws()
    {
        var (svc, db, _) = CreateCommandService();
        var owner = Guid.NewGuid();
        var device = Guid.NewGuid();
        db.Devices.Add(new Device { Id = device, OwnerId = owner, Platform = "linux", Status = "active", DisplayName = "x", CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ValidationException>(() => svc.LockAsync(owner, Guid.NewGuid(), device, 9999));
    }
}
