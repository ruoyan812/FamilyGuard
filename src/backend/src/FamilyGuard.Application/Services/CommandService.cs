using System.Text.Json;
using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.DTOs;
using FamilyGuard.Application.Exceptions;
using FamilyGuard.Domain.Entities;
using FamilyGuard.Security;
using Microsoft.EntityFrameworkCore;

namespace FamilyGuard.Application.Services;

/// <summary>
/// 指令下发：用家长会话密钥签名，经 WebSocket 推送到设备，并全量审计。
/// </summary>
public sealed class CommandService(
    IAppDbContext db,
    IConnectionRegistry connections,
    ISessionSigningService signing,
    IAuditService audit) : ICommandService
{
    public async Task<CommandAckDto> RemoteUnlockAsync(Guid ownerId, Guid sessionId, Guid deviceId, string reason, CancellationToken ct = default)
    {
        await EnsureOwnedAsync(ownerId, deviceId, ct);
        var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var nonce = Guid.NewGuid().ToString("N");
        var input = Signing.CommandSigningInput(deviceId, "remote_unlock", ts, nonce);
        var signature = await signing.SignAsync(sessionId, input, ct);

        var envelope = new Envelope
        {
            Type = "command.remote_unlock",
            Nonce = nonce,
            Payload = JsonSerializer.SerializeToElement(new { deviceId = deviceId.ToString(), reason, timestampMs = ts, signature })
        };
        await connections.SendToAgentAsync(deviceId, envelope);
        await audit.RecordAsync(ownerId, deviceId, "remote_unlock", "parent", new { reason }, ct: ct);
        return new CommandAckDto(Guid.Parse(envelope.Id), "accepted", DateTimeOffset.UtcNow);
    }

    public async Task<CommandAckDto> LockAsync(Guid ownerId, Guid sessionId, Guid deviceId, int durationMinutes, CancellationToken ct = default)
    {
        await EnsureOwnedAsync(ownerId, deviceId, ct);
        if (durationMinutes < 1 || durationMinutes > 1440)
            throw new ValidationException("限时锁时长须在 1-1440 分钟之间。");
        var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var nonce = Guid.NewGuid().ToString("N");
        var input = Signing.CommandSigningInput(deviceId, "lock", ts, nonce);
        var signature = await signing.SignAsync(sessionId, input, ct);

        var envelope = new Envelope
        {
            Type = "command.lock",
            Nonce = nonce,
            Payload = JsonSerializer.SerializeToElement(new { deviceId = deviceId.ToString(), durationMinutes, timestampMs = ts, signature })
        };
        await connections.SendToAgentAsync(deviceId, envelope);
        await audit.RecordAsync(ownerId, deviceId, "locked", "parent", new { durationMinutes }, ct: ct);
        return new CommandAckDto(Guid.Parse(envelope.Id), "accepted", DateTimeOffset.UtcNow);
    }

    private async Task EnsureOwnedAsync(Guid ownerId, Guid deviceId, CancellationToken ct)
    {
        var owned = await db.Devices.AnyAsync(d => d.Id == deviceId && d.OwnerId == ownerId, ct);
        if (!owned) throw new NotFoundException("设备不存在。");
    }
}
