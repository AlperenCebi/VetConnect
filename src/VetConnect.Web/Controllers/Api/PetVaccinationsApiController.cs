using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetConnect.Web.DTOs;
using VetConnect.Web.Services;

namespace VetConnect.Web.Controllers.Api;

// Evcil hayvanın geçmiş ve yaklaşan aşı kayıtlarını kaynak sahipliği (IDOR önleme)
// kontrolü altında ortak IVaccinationQueryService üzerinden sunan REST API denetleyicisidir.
[Authorize]
[Route("api/pets/{petId:int}/vaccinations")]
public sealed class PetVaccinationsApiController : ApiControllerBase
{
    private readonly IVaccinationQueryService _vaccinationQueryService;

    public PetVaccinationsApiController(IVaccinationQueryService vaccinationQueryService)
    {
        _vaccinationQueryService = vaccinationQueryService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(ApiPagedResult<VaccinationRecordDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetHistory(
        int petId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await _vaccinationQueryService.GetPetVaccinationsAsync(
            User, petId, page, pageSize, cancellationToken);

        return result.Succeeded ? Ok(result.Data) : FromServiceFailure(result);
    }

    [HttpGet("upcoming")]
    [ProducesResponseType(typeof(IReadOnlyList<UpcomingVaccinationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetUpcoming(
        int petId,
        [FromQuery] int days = 30,
        CancellationToken cancellationToken = default)
    {
        var result = await _vaccinationQueryService.GetUpcomingVaccinationsAsync(
            User, petId, days, cancellationToken);

        return result.Succeeded ? Ok(result.Data) : FromServiceFailure(result);
    }
}
