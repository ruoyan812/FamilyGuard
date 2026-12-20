using System.Security.Claims;
using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyGuard.Api.Controllers;

[ApiController]
[Route("v1/devices")]
public sealed class DevicesController(IDeviceService devices) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = "ParentOnly")]
    [Authorize(Policy = "TotpVerified")]
    public async Task<IActionResult> List(CancellationToken ct)
        => Ok(await devices.ListAsync(OwnerId(), ct));

    [HttpPost]
    [Authorize(Policy = "ParentOnly")]
    [Authorize(Policy = "TotpVerified")]
    public async Task<IActionResult> CreateBinding([FromBody] CreateBindingRequest request, CancellationToken ct)
        => StatusCode(201, await devices.CreateBindingCodeAsync(OwnerId(), request, ct));

    [HttpGet("{deviceId:guid}")]
    [Authorize(Policy = "ParentOnly")]
    [Authorize(Policy = "TotpVerified")]
    public async Task<IActionResult> Get(Guid deviceId, CancellationToken ct)
        => Ok(await devices.GetAsync(OwnerId(), deviceId, ct));

    [HttpDelete("{deviceId:guid}")]
    [Authorize(Policy = "ParentOnly")]
    [Authorize(Policy = "TotpVerified")]
    public async Task<IActionResult> Revoke(Guid deviceId, CancellationToken ct)
    {
        await devices.RevokeAsync(OwnerId(), deviceId, ct);
        return NoContent();
    }

    [HttpPost("bind")]
    [AllowAnonymous]
    public async Task<IActionResult> Bind([FromBody] BindRequest request, CancellationToken ct)
        => Ok(await devices.BindAsync(request, ct));

    [HttpPut("{deviceId:guid}/password")]
    [Authorize(Policy = "ParentOnly")]
    [Authorize(Policy = "TotpVerified")]
    public async Task<IActionResult> SetPassword(Guid deviceId, [FromBody] SetDevicePasswordRequest request, CancellationToken ct)
    {
        await devices.SetPasswordAsync(OwnerId(), deviceId, request, ct);
        return NoContent();
    }

    private Guid OwnerId()
    {
        var raw = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id) ? id : throw new UnauthorizedAccessException();
    }
}
