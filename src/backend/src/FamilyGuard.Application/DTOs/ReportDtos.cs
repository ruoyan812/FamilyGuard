namespace FamilyGuard.Application.DTOs;

public sealed record AuditQuery(Guid? DeviceId, DateTimeOffset? From, DateTimeOffset? To, string? Cursor, int Limit = 50);
public sealed record AuditEventDto(Guid Id, Guid? DeviceId, string EventType, string Actor, string DetailJson, DateTimeOffset OccurredAt);
public sealed record AuditPageDto(IReadOnlyList<AuditEventDto> Items, string? NextCursor);
public sealed record UsageReportDto(Guid DeviceId, DateOnly Date, int LockedMinutes, int UnlockedMinutes, int QuotaMinutes);
