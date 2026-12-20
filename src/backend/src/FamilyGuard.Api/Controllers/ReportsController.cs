using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyGuard.Api.Controllers;

/// <summary>
/// 使用时长报表：仅家长可见（V1 返回空列表占位，T9 实现统计）。
/// </summary>
[ApiController]
[Route("v1/reports")]
public sealed class ReportsController : ControllerBase
{
    [HttpGet("usage")]
    [Authorize(Policy = "ParentOnly")]
    [Authorize(Policy = "TotpVerified")]
    public IActionResult Usage([FromQuery] DateTime from, [FromQuery] DateTime to)
        => Ok(Array.Empty<object>());
}
