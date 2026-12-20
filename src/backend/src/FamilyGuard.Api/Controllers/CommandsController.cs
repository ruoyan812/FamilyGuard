using System.Security.Claims;
using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyGuard.Api.Controllers;

[ApiController]
[Route("v1/devices/{deviceId:guid}/commands")]
[Authorize(Policy = "ParentOnly")]
[Authorize(Policy = "TotpVerified")]
public sealed class CommandsController(ICommandService commands) : ControllerBase
{
    [HttpPost("unlock")]
    public async Task<IActionResult> Unlock(Guid deviceId, [FromBody] UnlockRequest request, CancellationToken ct)
        => Ok(await commands.RemoteUnlockAsync(OwnerId(), SessionId(), deviceId, request.Reason ?? "parent_remote", ct));

    [HttpPost("lock")]
    public async Task<IActionResult> Lock(Guid deviceId, [FromBody] LockRequest request, CancellationToken ct)
        => Ok(await commands.LockAsync(OwnerId(), SessionId(), deviceId, request.DurationMinutes, ct));

    private Guid OwnerId() => Guid.Parse(User.FindFirstValue("sub")!);
    private Guid SessionId() => Guid.Parse(User.FindFirstValue("sid")!);

    public sealed record UnlockRequest(string? Reason);
    public sealed record LockRequest(int DurationMinutes);
}
