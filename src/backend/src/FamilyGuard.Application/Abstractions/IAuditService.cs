using FamilyGuard.Application.DTOs;

namespace FamilyGuard.Application.Abstractions;

public interface IAuditService
{
    Task RecordAsync(Guid ownerId, Guid? deviceId, string eventType, string actor, object detail, DateTimeOffset? occurredAt = null, CancellationToken ct = default);
}
