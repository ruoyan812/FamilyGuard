using System.Security.Claims;
using FamilyGuard.Application.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyGuard.Api.Controllers;

/// <summary>家长会话签名端点，用于远程解锁指令签名（T1.4）。</summary>
[ApiController]
[Route("v1/signing")]
public sealed class SigningController(ISessionSigningService signing) : ControllerBase
{
    [HttpGet("public-key")]
    [Authorize]
    public async Task<IActionResult> PublicKey(CancellationToken ct)
    {
        if (!TryGetSessionId(out var sid)) return Unauthorized();
        return Ok(new { publicKey = await signing.GetPublicKeyAsync(sid, ct) });
    }

    [HttpPost("sign")]
    [Authorize]
    public async Task<IActionResult> Sign([FromBody] SignRequest request, CancellationToken ct)
    {
        if (!TryGetSessionId(out var sid)) return Unauthorized();
        var signature = await signing.SignAsync(sid, request.CanonicalJson, ct);
        return Ok(new { signature });
    }

    private bool TryGetSessionId(out Guid sid)
    {
        var raw = User.FindFirstValue("sid");
        return Guid.TryParse(raw, out sid);
    }

    public sealed record SignRequest(string CanonicalJson);
}
