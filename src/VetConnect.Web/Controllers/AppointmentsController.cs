using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Security;
using VetConnect.Web.Services;
using VetConnect.Web.ViewModels.Appointments;

namespace VetConnect.Web.Controllers;

// Randevu oluşturma, listeleme, detay, düzenleme, durum geçişleri ve güvenli silme
// ekranlarını yöneten ince MVC denetleyicisidir. Tüm çakışma, müsaitlik, sahiplik
// ve durum kuralları ortak IAppointmentService katmanına devredilir.
[Authorize]
public sealed class AppointmentsController : Controller
{
    private readonly IAppointmentService _appointmentService;
    private readonly IResourceOwnershipService _ownershipService;
    private readonly ApplicationDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public AppointmentsController(
        IAppointmentService appointmentService,
        IResourceOwnershipService ownershipService,
        ApplicationDbContext dbContext,
        TimeProvider timeProvider)
    {
        _appointmentService = appointmentService;
        _ownershipService = ownershipService;
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    [HttpGet]
    public async Task<IActionResult> Index(AppointmentStatus? status = null, CancellationToken cancellationToken = default)
    {
        var filter = new AppointmentFilter { Status = status };
        var result = await _appointmentService.GetAppointmentsAsync(User, filter, cancellationToken);
        if (!result.Succeeded)
        {
            return MapFailureResult(result.StatusCode);
        }

        var model = new AppointmentIndexViewModel
        {
            Appointments = result.Data ?? [],
            SelectedStatus = status,
            CanCreateAppointment = User.IsInRole(AppRoles.Member) || User.IsInRole(AppRoles.Admin)
        };

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken = default)
    {
        var result = await _appointmentService.GetAppointmentByIdAsync(User, id, cancellationToken);
        if (!result.Succeeded || result.Data is null)
        {
            return MapFailureResult(result.StatusCode);
        }

        return View(result.Data);
    }

    // Randevu oluşturma/düzenleme ekranlarında hizmet ve tarih seçildiğinde uygun veteriner
    // ve saatleri getiren MVC yardımcı uç noktasıdır. Gerçek rezervasyon garantisi değildir;
    // kayıt anında servis katmanında yeniden doğrulanır.
    [HttpGet]
    public async Task<IActionResult> AvailableSlots(
        int serviceId,
        DateOnly date,
        int? veterinarianId = null,
        CancellationToken cancellationToken = default)
    {
        var result = await _appointmentService.GetAvailableSlotsAsync(
            new AvailableSlotQuery
            {
                ServiceId = serviceId,
                Date = date,
                VeterinarianId = veterinarianId
            },
            cancellationToken);

        if (!result.Succeeded)
        {
            return StatusCode((int)result.StatusCode, new { error = result.ErrorMessage });
        }

        var payload = (result.Data ?? []).Select(v => new
        {
            veterinarianId = v.VeterinarianId,
            veterinarianName = v.VeterinarianName,
            title = v.Title,
            clinicName = v.ClinicName,
            slots = v.Slots.Select(s => new
            {
                startTimeLocal = s.StartTimeLocal.ToString("HH:mm", CultureInfo.InvariantCulture),
                endTimeLocal = s.EndTimeLocal.ToString("HH:mm", CultureInfo.InvariantCulture)
            })
        });

        return Json(payload);
    }

    [HttpGet]
    public async Task<IActionResult> Create(
        int? serviceId = null,
        DateOnly? date = null,
        CancellationToken cancellationToken = default)
    {
        if (!User.IsInRole(AppRoles.Member) && !User.IsInRole(AppRoles.Admin))
        {
            return Forbid();
        }

        var clinicToday = GetDefaultClinicDate();
        var model = new CreateAppointmentViewModel
        {
            ServiceId = serviceId ?? 0,
            Date = date ?? clinicToday.AddDays(1)
        };

        await PopulateCreateLookupsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateAppointmentViewModel model, CancellationToken cancellationToken = default)
    {
        if (!User.IsInRole(AppRoles.Member) && !User.IsInRole(AppRoles.Admin))
        {
            return Forbid();
        }

        if (!ModelState.IsValid)
        {
            await PopulateCreateLookupsAsync(model, cancellationToken);
            return View(model);
        }

        var startUtc = await TryConvertToClinicUtcAsync(model.ServiceId, model.Date, model.StartTimeLocal, cancellationToken);
        if (!startUtc.HasValue)
        {
            ModelState.AddModelError(nameof(model.StartTimeLocal), "Seçilen hizmet veya saat bilgisi geçersiz.");
            await PopulateCreateLookupsAsync(model, cancellationToken);
            return View(model);
        }

        var createResult = await _appointmentService.CreateAppointmentAsync(
            User,
            new CreateAppointmentRequest
            {
                PetId = model.PetId,
                ServiceId = model.ServiceId,
                VeterinarianId = model.VeterinarianId,
                StartTimeUtc = startUtc.Value,
                OwnerNotes = model.OwnerNotes
            },
            cancellationToken);

        if (!createResult.Succeeded || createResult.Data is null)
        {
            if (createResult.StatusCode is ServiceStatusCode.Forbidden or ServiceStatusCode.Unauthorized)
            {
                return MapFailureResult(createResult.StatusCode);
            }

            ModelState.AddModelError(string.Empty, createResult.ErrorMessage ?? "Randevu oluşturulamadı.");
            await PopulateCreateLookupsAsync(model, cancellationToken);
            return View(model);
        }

        TempData["SuccessMessage"] = "Randevunuz oluşturuldu ve onay bekliyor durumuna alındı.";
        return RedirectToAction(nameof(Details), new { id = createResult.Data.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken = default)
    {
        var result = await _appointmentService.GetAppointmentByIdAsync(User, id, cancellationToken);
        if (!result.Succeeded || result.Data is null)
        {
            return MapFailureResult(result.StatusCode);
        }

        if (!result.Data.CanEdit)
        {
            TempData["ErrorMessage"] = "Yalnızca onay bekleyen (Pending) ve size ait randevular düzenlenebilir.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var model = new EditAppointmentViewModel
        {
            Id = result.Data.Id,
            PetName = result.Data.PetName,
            ServiceId = result.Data.ServiceId,
            VeterinarianId = result.Data.VeterinarianId,
            Date = DateOnly.FromDateTime(result.Data.StartTimeLocal),
            StartTimeLocal = result.Data.StartTimeLocal.ToString("HH:mm", CultureInfo.InvariantCulture),
            OwnerNotes = result.Data.OwnerNotes
        };

        await PopulateEditLookupsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, EditAppointmentViewModel model, CancellationToken cancellationToken = default)
    {
        if (id != model.Id)
        {
            return BadRequest();
        }

        var existingResult = await _appointmentService.GetAppointmentByIdAsync(User, id, cancellationToken);
        if (!existingResult.Succeeded || existingResult.Data is null)
        {
            return MapFailureResult(existingResult.StatusCode);
        }

        model.PetName = existingResult.Data.PetName;

        if (!ModelState.IsValid)
        {
            await PopulateEditLookupsAsync(model, cancellationToken);
            return View(model);
        }

        var startUtc = await TryConvertToClinicUtcAsync(model.ServiceId, model.Date, model.StartTimeLocal, cancellationToken);
        if (!startUtc.HasValue)
        {
            ModelState.AddModelError(nameof(model.StartTimeLocal), "Seçilen hizmet veya saat bilgisi geçersiz.");
            await PopulateEditLookupsAsync(model, cancellationToken);
            return View(model);
        }

        var updateResult = await _appointmentService.UpdateAppointmentAsync(
            User,
            id,
            new UpdateAppointmentRequest
            {
                ServiceId = model.ServiceId,
                VeterinarianId = model.VeterinarianId,
                StartTimeUtc = startUtc.Value,
                OwnerNotes = model.OwnerNotes
            },
            cancellationToken);

        if (!updateResult.Succeeded || updateResult.Data is null)
        {
            if (updateResult.StatusCode is ServiceStatusCode.Forbidden or ServiceStatusCode.Unauthorized)
            {
                return MapFailureResult(updateResult.StatusCode);
            }

            ModelState.AddModelError(string.Empty, updateResult.ErrorMessage ?? "Randevu güncellenemedi.");
            await PopulateEditLookupsAsync(model, cancellationToken);
            return View(model);
        }

        TempData["SuccessMessage"] = "Randevu bilgileri başarıyla güncellendi.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Approve(int id, CancellationToken cancellationToken = default)
    {
        var result = await _appointmentService.ApproveAppointmentAsync(User, id, cancellationToken);
        return HandleTransitionRedirect(id, result, "Randevu onaylandı.");
    }

    [HttpPost]
    public async Task<IActionResult> Reject(int id, AppointmentReasonViewModel model, CancellationToken cancellationToken = default)
    {
        var result = await _appointmentService.RejectAppointmentAsync(User, id, model.Reason, cancellationToken);
        return HandleTransitionRedirect(id, result, "Randevu reddedildi.");
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(int id, AppointmentReasonViewModel model, CancellationToken cancellationToken = default)
    {
        var result = await _appointmentService.CancelAppointmentAsync(User, id, model.Reason, cancellationToken);
        return HandleTransitionRedirect(id, result, "Randevu iptal edildi.");
    }

    [HttpPost]
    public async Task<IActionResult> Complete(int id, CancellationToken cancellationToken = default)
    {
        var result = await _appointmentService.CompleteAppointmentAsync(User, id, cancellationToken);
        return HandleTransitionRedirect(id, result, "Randevu tamamlandı olarak işaretlendi.");
    }

    [Authorize(Policy = AppPolicies.RequireAdmin)]
    [HttpGet]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken = default)
    {
        var result = await _appointmentService.GetAppointmentByIdAsync(User, id, cancellationToken);
        if (!result.Succeeded || result.Data is null)
        {
            return MapFailureResult(result.StatusCode);
        }

        return View(result.Data);
    }

    [Authorize(Policy = AppPolicies.RequireAdmin)]
    [HttpPost, ActionName("Delete")]
    public async Task<IActionResult> DeleteConfirmed(int id, CancellationToken cancellationToken = default)
    {
        var result = await _appointmentService.DeleteAppointmentAsync(User, id, cancellationToken);
        if (!result.Succeeded)
        {
            if (result.StatusCode is ServiceStatusCode.Forbidden or ServiceStatusCode.Unauthorized or ServiceStatusCode.NotFound)
            {
                return MapFailureResult(result.StatusCode);
            }

            TempData["ErrorMessage"] = result.ErrorMessage ?? "Randevu silinemedi.";
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["SuccessMessage"] = "Randevu kaydı güvenli biçimde silindi.";
        return RedirectToAction(nameof(Index));
    }

    private IActionResult HandleTransitionRedirect(int id, ServiceResult<AppointmentDetailsDto> result, string successMessage)
    {
        if (!result.Succeeded)
        {
            if (result.StatusCode is ServiceStatusCode.Forbidden or ServiceStatusCode.Unauthorized or ServiceStatusCode.NotFound)
            {
                return MapFailureResult(result.StatusCode);
            }

            TempData["ErrorMessage"] = result.ErrorMessage ?? "İşlem gerçekleştirilemedi.";
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["SuccessMessage"] = successMessage;
        return RedirectToAction(nameof(Details), new { id });
    }

    private IActionResult MapFailureResult(ServiceStatusCode statusCode) => statusCode switch
    {
        ServiceStatusCode.Unauthorized => Challenge(),
        ServiceStatusCode.Forbidden => Forbid(),
        ServiceStatusCode.NotFound => NotFound(),
        _ => BadRequest()
    };

    private async Task PopulateCreateLookupsAsync(CreateAppointmentViewModel model, CancellationToken cancellationToken)
    {
        var userId = _ownershipService.GetCurrentUserId(User);
        var isAdmin = User.IsInRole(AppRoles.Admin);

        var petsQuery = _dbContext.Pets
            .AsNoTracking()
            .Include(p => p.Owner)
            .Where(p => p.IsActive);

        if (!isAdmin)
        {
            petsQuery = petsQuery.Where(p => p.OwnerId == userId);
        }

        var pets = await petsQuery
            .OrderBy(p => p.Name)
            .ToListAsync(cancellationToken);

        model.Pets = pets.Select(p => new SelectListItem
        {
            Value = p.Id.ToString(CultureInfo.InvariantCulture),
            Text = isAdmin ? $"{p.Name} ({p.Species}) - {p.Owner.FullName}" : $"{p.Name} ({p.Species})",
            Selected = p.Id == model.PetId
        }).ToList();

        model.Services = await LoadActiveServicesAsync(model.ServiceId, cancellationToken);

        if (model.ServiceId == 0 && model.Services.Count > 0 && int.TryParse(model.Services[0].Value, out var firstServiceId))
        {
            model.ServiceId = firstServiceId;
        }

        if (model.ServiceId > 0)
        {
            var slotsResult = await _appointmentService.GetAvailableSlotsAsync(
                new AvailableSlotQuery { ServiceId = model.ServiceId, Date = model.Date },
                cancellationToken);
            model.AvailableVeterinarians = slotsResult.Succeeded && slotsResult.Data is not null
                ? slotsResult.Data
                : [];
        }
    }

    private async Task PopulateEditLookupsAsync(EditAppointmentViewModel model, CancellationToken cancellationToken)
    {
        model.Services = await LoadActiveServicesAsync(model.ServiceId, cancellationToken);

        if (model.ServiceId > 0)
        {
            var slotsResult = await _appointmentService.GetAvailableSlotsAsync(
                new AvailableSlotQuery { ServiceId = model.ServiceId, Date = model.Date },
                cancellationToken);
            model.AvailableVeterinarians = slotsResult.Succeeded && slotsResult.Data is not null
                ? slotsResult.Data
                : [];
        }
    }

    private async Task<IReadOnlyList<SelectListItem>> LoadActiveServicesAsync(int selectedServiceId, CancellationToken cancellationToken)
    {
        var services = await _dbContext.Services
            .AsNoTracking()
            .Include(s => s.Clinic)
            .Where(s => s.IsActive && s.Clinic.IsActive)
            .OrderBy(s => s.Clinic.Name)
            .ThenBy(s => s.Name)
            .ToListAsync(cancellationToken);

        return services.Select(s => new SelectListItem
        {
            Value = s.Id.ToString(CultureInfo.InvariantCulture),
            Text = $"{s.Name} ({s.DurationMinutes} dk - {s.Price:N2} TL) — {s.Clinic.Name}",
            Selected = s.Id == selectedServiceId
        }).ToList();
    }

    private async Task<DateTime?> TryConvertToClinicUtcAsync(
        int serviceId,
        DateOnly date,
        string startTimeLocalText,
        CancellationToken cancellationToken)
    {
        if (!TimeOnly.TryParseExact(
                startTimeLocalText?.Trim(),
                "HH:mm",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var localTime))
        {
            return null;
        }

        var timeZoneId = await _dbContext.Services
            .AsNoTracking()
            .Where(s => s.Id == serviceId)
            .Select(s => s.Clinic.TimeZoneId)
            .SingleOrDefaultAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return null;
        }

        var timeZone = AppointmentService.ResolveClinicTimeZone(timeZoneId);
        return AppointmentService.ConvertClinicLocalToUtc(date, localTime, timeZone);
    }

    private DateOnly GetDefaultClinicDate()
    {
        var timeZone = AppointmentService.ResolveClinicTimeZone("Europe/Istanbul");
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(_timeProvider.GetUtcNow().UtcDateTime, timeZone);
        return DateOnly.FromDateTime(localNow);
    }
}
