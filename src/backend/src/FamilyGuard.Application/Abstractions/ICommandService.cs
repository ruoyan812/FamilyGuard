using FamilyGuard.Application.DTOs;

namespace FamilyGuard.Application.Abstractions;

public interface ICommandService
{
    Task<CommandAckDto> RemoteUnlockAsync(Guid ownerId, Guid sessionId, Guid deviceId, string reason, CancellationToken ct = default);
    Task<CommandAckDto> LockAsync(Guid ownerId, Guid sessionId, Guid deviceId, int durationMinutes, CancellationToken ct = default);
}
