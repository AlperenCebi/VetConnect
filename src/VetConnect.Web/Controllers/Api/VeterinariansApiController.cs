using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetConnect.Web.DTOs;
using VetConnect.Web.Services;

namespace VetConnect.Web.Controllers.Api;

// Aktif veteriner hekimleri uzmanlık alanı ve sunduğu hizmetlere göre LINQ ile
// filtreleyen salt okunur REST API denetleyicisidir.
[Route("api/veterinarians")]
public sealed class VeterinariansApiController : ApiControllerBase
{
    private readonly IVeterinarianQueryService _veterinarianQueryService;

    public VeterinariansApiController(IVeterinarianQueryService veterinarianQueryService)
    {
        _veterinarianQueryService = veterinarianQueryService;
    }

    [AllowAnonymous]
    [HttpGet]
    [ProducesResponseType(typeof(ApiPagedResult<VeterinarianSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetAll(
        [FromQuery] int? serviceId = null,
        [FromQuery] int? specialtyId = null,
        [FromQuery] int? clinicId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await _veterinarianQueryService.GetActiveVeterinariansAsync(
            serviceId,
            specialtyId,
            clinicId,
            page,
            pageSize,
            cancellationToken);

        return result.Succeeded ? Ok(result.Data) : FromServiceFailure(result);
    }
}
