using FamilyGuard.Application.DTOs;

namespace FamilyGuard.Application.Abstractions;

public interface IReportService
{
    Task<AuditPageDto> QueryAuditAsync(Guid ownerId, AuditQuery query, CancellationToken ct = default);
    Task<IReadOnlyList<UsageReportDto>> UsageAsync(Guid ownerId, Guid? deviceId, DateOnly from, DateOnly to, CancellationToken ct = default);
}
