using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.DTOs;
using Microsoft.EntityFrameworkCore;

namespace FamilyGuard.Application.Services;

/// <summary>
/// 审计与报表查询。所有查询强制按 ownerId 过滤，孩子端无对应接口（T1.3 鉴权已隔离）。
/// </summary>
public sealed class ReportService(IAppDbContext db) : IReportService
{
    public async Task<AuditPageDto> QueryAuditAsync(Guid ownerId, AuditQuery query, CancellationToken ct = default)
    {
        var q = db.AuditEvents.Where(e => e.OwnerId == ownerId);
        if (query.DeviceId.HasValue) q = q.Where(e => e.DeviceId == query.DeviceId);
        if (query.From.HasValue) q = q.Where(e => e.OccurredAt >= query.From);
        if (query.To.HasValue) q = q.Where(e => e.OccurredAt <= query.To);

        if (!string.IsNullOrWhiteSpace(query.Cursor) &&
            DateTimeOffset.TryParse(query.Cursor, out var cursorTime))
            q = q.Where(e => e.OccurredAt < cursorTime);

        var limit = Math.Clamp(query.Limit, 1, 200);
        var items = await q.OrderByDescending(e => e.OccurredAt)
                           .Take(limit + 1)
                           .ToListAsync(ct);
        var hasMore = items.Count > limit;
        var page = items.Take(limit).ToList();
        var next = hasMore ? page.Last().OccurredAt.ToString("O") : null;

        return new AuditPageDto(
            page.Select(e => new AuditEventDto(e.Id, e.DeviceId, e.EventType, e.Actor, e.DetailJson, e.OccurredAt)).ToList(),
            next);
    }

    public async Task<IReadOnlyList<UsageReportDto>> UsageAsync(Guid ownerId, Guid? deviceId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var deviceIds = await db.Devices.Where(d => d.OwnerId == ownerId).Select(d => d.Id).ToListAsync(ct);
        if (deviceId.HasValue && !deviceIds.Contains(deviceId.Value)) deviceId = null;

        var q = db.UsageDaily.Where(u => deviceIds.Contains(u.DeviceId) && u.Date >= from && u.Date <= to);
        if (deviceId.HasValue) q = q.Where(u => u.DeviceId == deviceId);

        var rows = await q.OrderBy(u => u.Date).ToListAsync(ct);
        return rows.Select(u => new UsageReportDto(u.DeviceId, u.Date, u.LockedMinutes, u.UnlockedMinutes, u.QuotaMinutes)).ToList();
    }
}
