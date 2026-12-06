using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetConnect.Web.DTOs;
using VetConnect.Web.Security;
using VetConnect.Web.Services;

namespace VetConnect.Web.Controllers.Api;

// Yalnızca Yönetici (Admin) rolünün erişebildiği hizmet bazlı LINQ raporlama uç noktasıdır.
[Authorize(Policy = AppPolicies.RequireAdmin)]
[Route("api/reports")]
public sealed class ReportsApiController : ApiControllerBase
{
    private readonly IReportService _reportService;

    public ReportsApiController(IReportService reportService)
    {
        _reportService = reportService;
    }

    [HttpGet("services")]
    [ProducesResponseType(typeof(ServiceReportResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetServiceReport(
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var result = await _reportService.GetServiceReportAsync(
            User, fromDate, toDate, cancellationToken);

        return result.Succeeded ? Ok(result.Data) : FromServiceFailure(result);
    }
}
