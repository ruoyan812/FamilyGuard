using System.Security.Claims;
using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyGuard.Api.Controllers;

[ApiController]
[Route("v1/auth")]
public sealed class AuthController(IAuthService auth) : ControllerBase
{
    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request, CancellationToken ct)
    {
        var result = await auth.RegisterAsync(request, ct);
        return StatusCode(201, result);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var result = await auth.LoginAsync(request, ct);
        return Ok(result);
    }

    [HttpPost("totp/verify")]
    [AllowAnonymous]
    public async Task<IActionResult> VerifyTotp([FromBody] TotpVerifyRequest request, CancellationToken ct)
    {
        var result = await auth.VerifyTotpAsync(request, ct);
        return Ok(result);
    }

    [HttpPost("totp/bind/confirm")]
    [AllowAnonymous]
    public async Task<IActionResult> ConfirmTotpBind([FromBody] TotpBindConfirmRequest request, CancellationToken ct)
    {
        var pair = await auth.ConfirmTotpBindAsync(request, ct);
        return Ok(pair);
    }

    [HttpPost("token/refresh")]
    [AllowAnonymous]
    public async Task<IActionResult> Refresh([FromBody] RefreshRequest request, CancellationToken ct)
    {
        var result = await auth.RefreshAsync(request, ct);
        return Ok(result);
    }

    [HttpPost("password/recover")]
    [AllowAnonymous]
    public async Task<IActionResult> RecoverPassword([FromBody] PasswordRecoverRequest request, CancellationToken ct)
    {
        var enroll = await auth.RecoverPasswordAsync(request, ct);
        return Ok(enroll);
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var sid = User.FindFirstValue("sid");
        if (!Guid.TryParse(sid, out var sessionId)) return Unauthorized();
        await auth.RevokeAsync(sessionId, ct);
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> Me(CancellationToken ct)
    {
        var sub = User.FindFirstValue(ClaimTypes.NameIdentifier)
                  ?? User.FindFirstValue("sub");
        if (!Guid.TryParse(sub, out var accountId)) return Unauthorized();
        var result = await auth.GetMeAsync(accountId, ct);
        return Ok(result);
    }
}
