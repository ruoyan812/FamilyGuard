using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyGuard.Api.Controllers;

/// <summary>策略接口：仅家长可见（V1 占位，T3 实现策略引擎）。</summary>
[ApiController]
[Route("v1/policies")]
public sealed class PoliciesController : ControllerBase
{
    [HttpGet("global")]
    [Authorize(Policy = "ParentOnly")]
    [Authorize(Policy = "TotpVerified")]
    public IActionResult GetGlobal() => Ok(new { mode = "per_device", version = 0 });

    [HttpPut("mode")]
    [Authorize(Policy = "ParentOnly")]
    [Authorize(Policy = "TotpVerified")]
    public IActionResult SetMode([FromBody] ModeRequest request) => Ok(new { mode = request.Mode });

    public sealed record ModeRequest(string Mode);
}
