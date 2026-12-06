using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetConnect.Web.DTOs;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Services;

namespace VetConnect.Web.Controllers.Api;

// Randevu uygun saat sorgulama, rol kapsamlı listeleme, detay ve güvenli oluşturma
// uç noktalarını sunar. Tüm çakışma, çalışma saati, sahiplik ve BEGIN IMMEDIATE
// eş zamanlılık kuralları doğrudan ortak IAppointmentService üzerinden yürütülür.
[Route("api/appointments")]
public sealed class AppointmentsApiController : ApiControllerBase
{
    private const int MaxPageSize = 50;

    private readonly IAppointmentService _appointmentService;

    public AppointmentsApiController(IAppointmentService appointmentService)
    {
        _appointmentService = appointmentService;
    }

    [AllowAnonymous]
    [HttpGet("availability")]
    [ProducesResponseType(typeof(IReadOnlyList<AvailableVeterinarianSlotsDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAvailability(
        [FromQuery] int serviceId,
        [FromQuery] DateOnly? date,
        [FromQuery] int? veterinarianId = null,
        CancellationToken cancellationToken = default)
    {
        if (serviceId <= 0)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Geçersiz İstek",
                detail: "Geçerli bir hizmet kimliği (serviceId) belirtilmelidir.",
                instance: HttpContext.Request.Path);
        }

        if (!date.HasValue)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Geçersiz İstek",
                detail: "Geçerli bir tarih (date, YYYY-MM-DD) belirtilmelidir.",
                instance: HttpContext.Request.Path);
        }

        if (veterinarianId.HasValue && veterinarianId.Value <= 0)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Geçersiz İstek",
                detail: "Veteriner kimliği (veterinarianId) pozitif tam sayı olmalıdır.",
                instance: HttpContext.Request.Path);
        }

        var result = await _appointmentService.GetAvailableSlotsAsync(
            new AvailableSlotQuery
            {
                ServiceId = serviceId,
                Date = date.Value,
                VeterinarianId = veterinarianId
            },
            cancellationToken);

        return result.Succeeded ? Ok(result.Data) : FromServiceFailure(result);
    }

    [Authorize]
    [HttpGet]
    [ProducesResponseType(typeof(ApiPagedResult<AppointmentSummaryApiResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetAll(
        [FromQuery] AppointmentStatus? status = null,
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        [FromQuery] int? petId = null,
        [FromQuery] int? veterinarianId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (page < 1)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Geçersiz İstek",
                detail: "Sayfa numarası (page) en az 1 olmalıdır.",
                instance: HttpContext.Request.Path);
        }

        if (pageSize < 1 || pageSize > MaxPageSize)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Geçersiz İstek",
                detail: $"Sayfa boyutu (pageSize) 1 ile {MaxPageSize} arasında olmalıdır.",
                instance: HttpContext.Request.Path);
        }

        if (fromDate.HasValue && toDate.HasValue && fromDate.Value > toDate.Value)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Geçersiz İstek",
                detail: "Başlangıç tarihi (fromDate) bitiş tarihinden (toDate) büyük olamaz.",
                instance: HttpContext.Request.Path);
        }

        var result = await _appointmentService.GetAppointmentsAsync(
            User,
            new AppointmentFilter
            {
                Status = status,
                FromDate = fromDate,
                ToDate = toDate,
                PetId = petId,
                VeterinarianId = veterinarianId
            },
            cancellationToken);

        if (!result.Succeeded)
        {
            return FromServiceFailure(result);
        }

        var allItems = result.Data ?? [];
        var paged = allItems
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(AppointmentSummaryApiResponse.FromDetails)
            .ToList();

        return Ok(new ApiPagedResult<AppointmentSummaryApiResponse>
        {
            Page = page,
            PageSize = pageSize,
            TotalCount = allItems.Count,
            Items = paged
        });
    }

    [Authorize]
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(AppointmentDetailApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id, CancellationToken cancellationToken = default)
    {
        if (id <= 0)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Geçersiz İstek",
                detail: "Randevu kimliği pozitif tam sayı olmalıdır.",
                instance: HttpContext.Request.Path);
        }

        var result = await _appointmentService.GetAppointmentByIdAsync(User, id, cancellationToken);
        if (!result.Succeeded || result.Data is null)
        {
            return FromServiceFailure(result);
        }

        return Ok(AppointmentDetailApiResponse.FromDetails(result.Data));
    }

    // Cookie tabanlı oturumla gelen POST istekleri global AutoValidateAntiforgeryTokenAttribute
    // filtresi tarafından X-CSRF-TOKEN başlığıyla korunur; iş kuralları ortak serviste çalışır.
    [Authorize]
    [HttpPost]
    [ProducesResponseType(typeof(AppointmentDetailApiResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        [FromBody] CreateAppointmentApiRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await _appointmentService.CreateAppointmentAsync(
            User,
            new CreateAppointmentRequest
            {
                PetId = request.PetId,
                VeterinarianId = request.VeterinarianId,
                ServiceId = request.ServiceId,
                StartTimeUtc = request.StartTimeUtc,
                OwnerNotes = request.OwnerNotes
            },
            cancellationToken);

        if (!result.Succeeded || result.Data is null)
        {
            return FromServiceFailure(result);
        }

        var response = AppointmentDetailApiResponse.FromDetails(result.Data);
        return CreatedAtAction(nameof(GetById), new { id = response.Id }, response);
    }
}
