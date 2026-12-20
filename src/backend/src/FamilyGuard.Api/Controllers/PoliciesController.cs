using System.Security.Claims;
using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyGuard.Api.Controllers;

[ApiController]
[Route("v1/policies")]
[Authorize(Policy = "ParentOnly")]
[Authorize(Policy = "TotpVerified")]
public sealed class PoliciesController(IPolicyService policies) : ControllerBase
{
    [HttpGet("mode")]
    public async Task<IActionResult> GetMode(CancellationToken ct) => Ok(new { mode = await policies.GetModeAsync(OwnerId(), ct) });

    [HttpPut("mode")]
    public async Task<IActionResult> SetMode([FromBody] ModeRequest request, CancellationToken ct)
        => Ok(new { mode = await policies.SetModeAsync(OwnerId(), request.Mode, ct) });

    [HttpGet("global")]
    public async Task<IActionResult> GetGlobal(CancellationToken ct)
        => Ok(await policies.GetPolicyAsync(OwnerId(), "global", null, ct));

    [HttpPut("global")]
    public async Task<IActionResult> SetGlobal([FromBody] SetPolicyRequest request, CancellationToken ct)
        => Ok(await policies.SetPolicyAsync(OwnerId(), request with { Scope = "global", DeviceId = null }, ct));

    [HttpGet("devices/{deviceId:guid}")]
    public async Task<IActionResult> GetDevice(Guid deviceId, CancellationToken ct)
        => Ok(await policies.GetPolicyAsync(OwnerId(), "device", deviceId, ct));

    [HttpPut("devices/{deviceId:guid}")]
    public async Task<IActionResult> SetDevice(Guid deviceId, [FromBody] SetPolicyRequest request, CancellationToken ct)
        => Ok(await policies.SetPolicyAsync(OwnerId(), request with { Scope = "device", DeviceId = deviceId }, ct));

    private Guid OwnerId()
    {
        var raw = User.FindFirstValue("sub");
        return Guid.TryParse(raw, out var id) ? id : throw new UnauthorizedAccessException();
    }

    public sealed record ModeRequest(string Mode);
}
