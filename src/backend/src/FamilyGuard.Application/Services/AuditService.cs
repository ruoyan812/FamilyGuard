using System.Text.Json;
using FamilyGuard.Application.Abstractions;
using FamilyGuard.Domain.Entities;

namespace FamilyGuard.Application.Services;

public sealed class AuditService(IAppDbContext db) : IAuditService
{
    public async Task RecordAsync(Guid ownerId, Guid? deviceId, string eventType, string actor, object detail, DateTimeOffset? occurredAt = null, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        db.AuditEvents.Add(new AuditEvent
        {
            OwnerId = ownerId,
            DeviceId = deviceId,
            EventType = eventType,
            Actor = actor,
            DetailJson = JsonSerializer.Serialize(detail),
            OccurredAt = occurredAt ?? now,
            CreatedAt = now
        });
        await db.SaveChangesAsync(ct);
    }
}
