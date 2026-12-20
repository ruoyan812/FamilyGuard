using System.Security.Claims;
using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyGuard.Api.Controllers;

/// <summary>使用时长报表与审计：仅家长可见（T9）。</summary>
[ApiController]
[Authorize(Policy = "ParentOnly")]
[Authorize(Policy = "TotpVerified")]
public sealed class ReportsController(IReportService reports) : ControllerBase
{
    [HttpGet("v1/reports/usage")]
    public async Task<IActionResult> Usage([FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] Guid? deviceId, CancellationToken ct)
        => Ok(await reports.UsageAsync(OwnerId(), deviceId, from, to, ct));

    [HttpGet("v1/audit")]
    public async Task<IActionResult> Audit([FromQuery] Guid? deviceId, [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to, [FromQuery] string? cursor, [FromQuery] int limit = 50, CancellationToken ct = default)
        => Ok(await reports.QueryAuditAsync(OwnerId(), new AuditQuery(deviceId, from, to, cursor, limit), ct));

    private Guid OwnerId() => Guid.Parse(User.FindFirstValue("sub")!);
}
