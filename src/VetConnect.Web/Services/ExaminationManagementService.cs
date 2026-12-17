
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Security;
using VetConnect.Web.ViewModels.Examination;
using System.ComponentModel.DataAnnotations;
using Microsoft.Data.Sqlite;

namespace VetConnect.Web.Services;

public class ExaminationManagementService
{
    private readonly ApplicationDbContext _context;
    private readonly IResourceOwnershipService _ownershipService;
    private readonly IAppointmentService _appointmentService;

    public ExaminationManagementService(
        ApplicationDbContext context,
        IResourceOwnershipService ownershipService,
        IAppointmentService appointmentService)
    {
        _context = context;
        _ownershipService = ownershipService;
        _appointmentService = appointmentService;
    }

    // Kullanıcı hesabının aktifliğini kontrol et.
    private async Task<bool> IsActiveUserAsync(
        ClaimsPrincipal actor)
    {
        string? userId =
            _ownershipService.GetCurrentUserId(actor);

        if (userId == null)
        {
            return false;
        }

        return await _context.Users.AnyAsync(
            u => u.Id == userId && u.IsActive);
    }

    // Muayene düzenlemeye uygun randevu durumları.
    private bool IsEditableStatus(AppointmentStatus status)
    {
        return status == AppointmentStatus.Approved ||
               status == AppointmentStatus.Completed;
    }

    // Randevu bilgilerini muayene ViewModel'ine dönüştür.
    private async Task<ExaminationDisplayViewModel>
        CreateDisplayModelAsync(
            ClaimsPrincipal actor,
            AppointmentDetailsDto appointment)
    {
        bool canEdit = false;

        if (actor.IsInRole(AppRoles.Veterinarian) &&
            IsEditableStatus(appointment.Status))
        {
            canEdit = await _ownershipService
                .CanEditExaminationNotesAsync(
                    actor, appointment.Id);
        }

        return new ExaminationDisplayViewModel
        {
            AppointmentId = appointment.Id,

            PetId = appointment.PetId,

            PetName = appointment.PetName,

            OwnerName = appointment.OwnerName,

            VeterinarianName = appointment.VeterinarianName,

            ServiceName = appointment.ServiceName,

            StartTimeLocal = appointment.StartTimeLocal,

            Status = appointment.Status,

            ExaminationNotes = appointment.ExaminationNotes,

            Diagnosis = appointment.Diagnosis,

            TreatmentPlan = appointment.TreatmentPlan,

            UpdatedAtUtc = appointment.UpdatedAtUtc,

            CanEdit = canEdit
        };
    }

    // Kullanıcının erişebildiği muayeneleri listele.
    public async Task<List<ExaminationDisplayViewModel>>
        GetExaminationsAsync(
            ClaimsPrincipal actor,
            int? petId = null)
    {
        var models = new List<ExaminationDisplayViewModel>();

        if (!await IsActiveUserAsync(actor))
        {
            return models;
        }

        var filter = new AppointmentFilter
        {
            PetId = petId
        };

        var result = await _appointmentService
            .GetAppointmentsAsync(actor, filter);

        if (!result.Succeeded || result.Data == null)
        {
            return models;
        }

        foreach (var appointment in result.Data
            .OrderByDescending(a => a.StartTimeUtc))
        {
            bool hasExamination =
                !string.IsNullOrWhiteSpace(
                    appointment.ExaminationNotes) ||
                !string.IsNullOrWhiteSpace(
                    appointment.Diagnosis) ||
                !string.IsNullOrWhiteSpace(
                    appointment.TreatmentPlan);

            if (!IsEditableStatus(appointment.Status) &&
                !hasExamination)
            {
                continue;
            }

            var model = await CreateDisplayModelAsync(
                actor, appointment);

            models.Add(model);
        }

        return models;
    }

    // Belirli bir muayenenin detaylarını getir.
    public async Task<ExaminationDisplayViewModel?>
        GetExaminationByIdAsync(
            ClaimsPrincipal actor,
            int appointmentId)
    {
        if (!await IsActiveUserAsync(actor))
        {
            return null;
        }

        bool canView = await _ownershipService
            .CanViewAppointmentAsync(
                actor, appointmentId);

        if (!canView)
        {
            return null;
        }

        var result = await _appointmentService
            .GetAppointmentByIdAsync(
                actor, appointmentId);

        if (!result.Succeeded || result.Data == null)
        {
            return null;
        }

        return await CreateDisplayModelAsync(
            actor, result.Data);
    }
    public async Task<ExaminationFormViewModel?>
    GetEditModelAsync(
        ClaimsPrincipal actor,
        int appointmentId)
    {
        var stamp = await _context.Appointments
            .AsNoTracking()
            .Where(a => a.Id == appointmentId)
            .Select(a => (Guid?)a.ConcurrencyStamp)
            .SingleOrDefaultAsync();

        if (!stamp.HasValue)
        {
            return null;
        }

        var examination = await GetExaminationByIdAsync(
            actor, appointmentId);

        if (examination == null || !examination.CanEdit)
        {
            return null;
        }

        return new ExaminationFormViewModel
        {
            AppointmentId = examination.AppointmentId,
            PetName = examination.PetName,
            OwnerName = examination.OwnerName,
            VeterinarianName = examination.VeterinarianName,
            ServiceName = examination.ServiceName,
            StartTimeLocal = examination.StartTimeLocal,
            Status = examination.Status,
            ExaminationNotes = examination.ExaminationNotes,
            Diagnosis = examination.Diagnosis,
            TreatmentPlan = examination.TreatmentPlan,
            ConcurrencyStamp = stamp.Value
        };
    }
    private ServiceResult ValidateExamination(
    ExaminationFormViewModel model)
    {
        var validationResults = new List<ValidationResult>();

        bool isValid = Validator.TryValidateObject(
            model,
            new ValidationContext(model),
            validationResults,
            true);

        if (!isValid)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.ValidationError,
                "Muayene bilgilerini kontrol ediniz.",
                validationResults.Select(v =>
                    v.ErrorMessage ?? "Geçersiz değer."));
        }

        if (!model.ConcurrencyStamp.HasValue ||
            model.ConcurrencyStamp.Value == Guid.Empty)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.ValidationError,
                "Geçerli kayıt sürümü bulunamadı.");
        }

        return ServiceResult.Success();
    }

    public async Task<ServiceResult> SaveExaminationAsync(
    ClaimsPrincipal actor,
    int appointmentId,
    ExaminationFormViewModel model)
    {
        if (actor.Identity?.IsAuthenticated != true)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Unauthorized,
                "Oturum açmanız gerekiyor.");
        }

        // Eş zamanlı yazma işlemlerinde SQLite kilitlenmelerini
        // ortak transaction ve yeniden deneme mekanizmasıyla yönetiyoruz.
        return await SqliteWriteTransactionHelper.ExecuteAsync(
            _context, async cancellationToken =>
            {
                if (!await IsActiveUserAsync(actor) ||
                !actor.IsInRole(AppRoles.Veterinarian))
                {
                    return ServiceResult.Failure(
                    ServiceStatusCode.Forbidden,
                    "Muayene bilgilerini düzenleme yetkiniz yok.");
                }

                var appointment = await _context.Appointments
                .SingleOrDefaultAsync(
                    a => a.Id == appointmentId,
                    cancellationToken);

                if (appointment == null)
                {
                    return ServiceResult.Failure(
                    ServiceStatusCode.NotFound,
                    "Randevu bulunamadı.");
                }

                // Yalnızca randevuya atanmış veteriner düzenleyebilir.
                bool canEdit = await _ownershipService
                .CanEditExaminationNotesAsync(
                    actor, appointmentId);

                if (!canEdit)
                {
                    return ServiceResult.Failure(
                    ServiceStatusCode.Forbidden,
                    "Bu randevunun muayene bilgilerini düzenleyemezsiniz.");
                }

                // Randevu durumu transaction içerisinde kontrol edilir.
                if (!IsEditableStatus(appointment.Status))
                {
                    return ServiceResult.Failure(
                    ServiceStatusCode.Conflict,
                    "Yalnızca onaylanmış veya tamamlanmış randevulara muayene bilgisi girilebilir.");
                }

                var validationResult = ValidateExamination(model);

                if (!validationResult.Succeeded)
                {
                    return validationResult;
                }

                // Eski form sürümünün güncel kaydı ezmesini engelle.
                if (appointment.ConcurrencyStamp !=
                model.ConcurrencyStamp.GetValueOrDefault())
                {
                    return ServiceResult.Failure(
                    ServiceStatusCode.Conflict,
                    "Muayene kaydı başka bir işlem tarafından güncellendi. Sayfayı yeniden açınız.");
                }

                appointment.ExaminationNotes =
                string.IsNullOrWhiteSpace(model.ExaminationNotes)
                    ? null
                    : model.ExaminationNotes.Trim();

                appointment.Diagnosis =
                string.IsNullOrWhiteSpace(model.Diagnosis)
                    ? null
                    : model.Diagnosis.Trim();

                appointment.TreatmentPlan =
                string.IsNullOrWhiteSpace(model.TreatmentPlan)
                    ? null
                    : model.TreatmentPlan.Trim();

                try
                {
                    await _context.SaveChangesAsync(cancellationToken);

                    return ServiceResult.Success();
                }
                catch (DbUpdateConcurrencyException)
                {
                    _context.Entry(appointment).State =
                    EntityState.Detached;

                    return ServiceResult.Failure(
                    ServiceStatusCode.Conflict,
                    "Kayıt eş zamanlı olarak değiştirildi. Sayfayı yeniden açıp tekrar deneyiniz.");
                }
                catch (DbUpdateException ex)
                when (ex.InnerException is SqliteException
                {
                    SqliteErrorCode: 5 or 6
                } sqliteException)
                {
                    // EF Core tarafından sarmalanan SQLite kilit hatasını
                    // ortak helper'ın yeniden deneme mekanizmasına aktar.
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo
                    .Capture(sqliteException).Throw();

                    throw;
                }
            });
    }

}
