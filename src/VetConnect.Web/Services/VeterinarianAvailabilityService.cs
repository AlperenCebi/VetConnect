
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Security;
using VetConnect.Web.ViewModels.Veterinarian;

namespace VetConnect.Web.Services;

public class VeterinarianAvailabilityService
{
    private readonly ApplicationDbContext _context;
    private readonly IResourceOwnershipService _ownershipService;

    public VeterinarianAvailabilityService(
        ApplicationDbContext context,
        IResourceOwnershipService ownershipService)
    {
        _context = context;
        _ownershipService = ownershipService;
    }

    // Veterinerin müsaitlik bilgilerini listeleme.
    public async Task<VeterinarianAvailabilityListViewModel?>
        GetAvailabilitiesAsync(
            ClaimsPrincipal actor, int veterinarianId)
    {
        if (actor.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        bool isAdmin = actor.IsInRole(AppRoles.Admin);
        bool isVeterinarian = actor.IsInRole(AppRoles.Veterinarian);
        bool isMember = actor.IsInRole(AppRoles.Member);

        if (!isAdmin && !isVeterinarian && !isMember)
        {
            return null;
        }

        bool canManage = await _ownershipService
            .CanManageVeterinarianAvailabilityAsync(
                actor, veterinarianId);

        var query = _context.Veterinarians
            .AsNoTracking()
            .Include(v => v.User)
            .AsQueryable();

        if (!isAdmin)
        {
            query = query.Where(v =>
                v.IsActive &&
                v.User.IsActive &&
                v.Clinic.IsActive);

            if (isVeterinarian && !canManage)
            {
                return null;
            }
        }

        var veterinarian = await query.SingleOrDefaultAsync(
            v => v.Id == veterinarianId);

        if (veterinarian == null)
        {
            return null;
        }

        var availabilityQuery = _context.VeterinarianAvailabilities
            .AsNoTracking()
            .Where(a => a.VeterinarianId == veterinarianId);

        // Üyeler yalnızca aktif müsaitlikleri görebilir.
        if (!canManage)
        {
            availabilityQuery = availabilityQuery
                .Where(a => a.IsAvailable);
        }

        var availabilities = await availabilityQuery.ToListAsync();

        var model = new VeterinarianAvailabilityListViewModel
        {
            VeterinarianId = veterinarian.Id,
            VeterinarianName = veterinarian.User.FullName,
            CanManage = canManage
        };

        model.Availabilities = availabilities
            .OrderBy(a => ((int)a.DayOfWeek + 6) % 7)
            .ThenBy(a => a.StartTime)
            .Select(a => new VeterinarianAvailabilityViewModel
            {
                Id = a.Id,
                VeterinarianId = a.VeterinarianId,
                VeterinarianName = veterinarian.User.FullName,
                DayOfWeek = a.DayOfWeek,
                StartTime = a.StartTime,
                EndTime = a.EndTime,
                IsAvailable = a.IsAvailable
            })
            .ToList();

        return model;
    }


    // Müsaitlik ekleme ve düzenleme işlemleri için ortak doğrulama.
    private async Task<ServiceResult> ValidateAvailabilityAsync(
        Veterinarian veterinarian,
        VeterinarianAvailabilityViewModel model,
        int? excludeAvailabilityId = null)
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
                "Müsaitlik bilgilerini kontrol ediniz.",
                validationResults.Select(v =>
                    v.ErrorMessage ?? "Geçersiz değer."));
        }

        if (!model.DayOfWeek.HasValue ||
            !model.StartTime.HasValue ||
            !model.EndTime.HasValue)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.ValidationError,
                "Gün ve saat bilgileri zorunludur.");
        }

        DayOfWeek day = model.DayOfWeek.Value;
        TimeOnly startTime = model.StartTime.Value;
        TimeOnly endTime = model.EndTime.Value;

        // Başlangıç ve bitiş saati kontrolü.
        if (startTime >= endTime)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.ValidationError,
                "Başlangıç saati bitiş saatinden önce olmalıdır.");
        }

        // Aktif müsaitliklerde klinik çalışma saatlerini kontrol et.
        if (model.IsAvailable)
        {
            if (!veterinarian.IsActive ||
                !veterinarian.User.IsActive ||
                !veterinarian.Clinic.IsActive)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.ValidationError,
                    "Pasif veteriner veya klinik için aktif müsaitlik tanımlanamaz.");
            }

            var workingHour = await _context.ClinicWorkingHours
                .AsNoTracking()
                .SingleOrDefaultAsync(w =>
                    w.ClinicId == veterinarian.ClinicId &&
                    w.DayOfWeek == day);

            if (workingHour == null ||
                workingHour.IsClosed ||
                !workingHour.OpenTime.HasValue ||
                !workingHour.CloseTime.HasValue)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.ValidationError,
                    "Klinik seçilen günde kapalıdır.");
            }

            if (startTime < workingHour.OpenTime.Value ||
                endTime > workingHour.CloseTime.Value)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.ValidationError,
                    "Müsaitlik saatleri klinik çalışma saatleri içerisinde olmalıdır.");
            }
        }

        // Aynı gün içerisindeki mevcut vardiyaları getir.
        var existingAvailabilities = await _context
            .VeterinarianAvailabilities
            .AsNoTracking()
            .Where(a =>
                a.VeterinarianId == veterinarian.Id &&
                a.DayOfWeek == day)
            .ToListAsync();

        // Vardiyaların birbiriyle çakışmasını engelle.
        bool hasOverlap = existingAvailabilities.Any(a =>
            a.Id != excludeAvailabilityId &&
            a.StartTime < endTime &&
            a.EndTime > startTime);

        if (hasOverlap)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Conflict,
                "Seçilen saat aralığı mevcut bir vardiyayla çakışmaktadır.");
        }

        return ServiceResult.Success();
    }

    // Yeni veteriner müsaitliği oluşturma.
    public async Task<ServiceResult> CreateAvailabilityAsync(
        ClaimsPrincipal actor,
        int veterinarianId,
        VeterinarianAvailabilityViewModel model)
    {
        if (actor.Identity?.IsAuthenticated != true)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Unauthorized,
                "Oturum açmanız gerekiyor.");
        }

        // BEGIN IMMEDIATE + busy_timeout + sınırlı retry ile SQLite yazma kilit çakışmalarının
        // kontrolsüz HTTP 500 hatasına dönüşmesini önlüyoruz.
        return await SqliteWriteTransactionHelper.ExecuteAsync(_context, async ct =>
        {
            // Merkezi sahiplik ve yetkilendirme kontrolü.
            bool canManage = await _ownershipService
                .CanManageVeterinarianAvailabilityAsync(
                    actor, veterinarianId, ct);

            if (!canManage)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.Forbidden,
                    "Bu veterinerin müsaitliğini düzenleme yetkiniz yok.");
            }

            var veterinarian = await _context.Veterinarians
                .Include(v => v.User)
                .Include(v => v.Clinic)
                .SingleOrDefaultAsync(v => v.Id == veterinarianId, ct);

            if (veterinarian == null)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.NotFound,
                    "Veteriner bulunamadı.");
            }

            // Ortak doğrulama metodunu çalıştır.
            var validationResult = await ValidateAvailabilityAsync(
                veterinarian, model);

            if (!validationResult.Succeeded)
            {
                return validationResult;
            }

            // Doğrulama sonrası da null-forgiving (!) yerine açık null kontrolüyle devam ediyoruz.
            if (model.DayOfWeek is not DayOfWeek day ||
                model.StartTime is not TimeOnly startTime ||
                model.EndTime is not TimeOnly endTime)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.ValidationError,
                    "Gün ve saat bilgileri zorunludur.");
            }

            VeterinarianAvailability availability =
                new VeterinarianAvailability
                {
                    VeterinarianId = veterinarianId,
                    DayOfWeek = day,
                    StartTime = startTime,
                    EndTime = endTime,
                    IsAvailable = model.IsAvailable
                };

            _context.VeterinarianAvailabilities.Add(availability);

            await _context.SaveChangesAsync(ct);

            return ServiceResult.Success();
        });
    }

    // Müsaitlik değişikliğinin mevcut randevulara etkisini kontrol et.
    private async Task<ServiceResult> ValidateAppointmentProtectionAsync(
        Veterinarian veterinarian,
        VeterinarianAvailability currentAvailability,
        VeterinarianAvailabilityViewModel? newModel = null)
    {
        // Pasif vardiyalar randevu oluşturmak için kullanılmaz.
        if (!currentAvailability.IsAvailable)
        {
            return ServiceResult.Success();
        }

        DateTime now = DateTime.UtcNow;

        var appointments = await _context.Appointments
            .AsNoTracking()
            .Where(a =>
                a.VeterinarianId == veterinarian.Id &&
                a.EndTimeUtc > now &&
                (a.Status == AppointmentStatus.Pending ||
                 a.Status == AppointmentStatus.Approved))
            .ToListAsync();

        if (appointments.Count == 0)
        {
            return ServiceResult.Success();
        }

        var timeZone = AppointmentService.ResolveClinicTimeZone(
        veterinarian.Clinic.TimeZoneId);

        // Düzenlenen veya silinen vardiya dışındaki aktif vardiyalar.
        var otherAvailabilities = await _context
            .VeterinarianAvailabilities
            .AsNoTracking()
            .Where(a =>
                a.VeterinarianId == veterinarian.Id &&
                a.Id != currentAvailability.Id &&
                a.IsAvailable)
            .ToListAsync();

        foreach (var appointment in appointments)
        {
            DateTime localStart = TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.SpecifyKind(
                    appointment.StartTimeUtc, DateTimeKind.Utc),
                timeZone);

            DateTime localEnd = TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.SpecifyKind(
                    appointment.EndTimeUtc, DateTimeKind.Utc),
                timeZone);

            TimeOnly startTime = TimeOnly.FromDateTime(localStart);
            TimeOnly endTime = TimeOnly.FromDateTime(localEnd);

            // Randevu mevcut vardiyaya ait mi?
            bool fitsCurrentAvailability =
                localStart.Date == localEnd.Date &&
                localStart.DayOfWeek == currentAvailability.DayOfWeek &&
                startTime >= currentAvailability.StartTime &&
                endTime <= currentAvailability.EndTime;

            if (!fitsCurrentAvailability)
            {
                continue;
            }

            // Düzenleme sonrasında randevu korunuyor mu?
            bool fitsNewAvailability =
                newModel != null &&
                newModel.IsAvailable &&
                newModel.DayOfWeek == localStart.DayOfWeek &&
                newModel.StartTime.HasValue &&
                newModel.EndTime.HasValue &&
                startTime >= newModel.StartTime.Value &&
                endTime <= newModel.EndTime.Value;

            // Başka bir aktif vardiya randevuyu kapsıyor mu?
            bool fitsOtherAvailability =
                otherAvailabilities.Any(a =>
                    a.DayOfWeek == localStart.DayOfWeek &&
                    startTime >= a.StartTime &&
                    endTime <= a.EndTime);

            if (!fitsNewAvailability && !fitsOtherAvailability)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.Conflict,
                    "Bu işlem mevcut bekleyen veya onaylanmış randevuları etkilemektedir.");
            }
        }

        return ServiceResult.Success();
    }

    // Mevcut veteriner müsaitliğini güncelleme.
    public async Task<ServiceResult> UpdateAvailabilityAsync(
        ClaimsPrincipal actor,
        int veterinarianId,
        int availabilityId,
        VeterinarianAvailabilityViewModel model)
    {
        if (actor.Identity?.IsAuthenticated != true)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Unauthorized,
                "Oturum açmanız gerekiyor.");
        }

        return await SqliteWriteTransactionHelper.ExecuteAsync(_context, async ct =>
        {
            bool canManage = await _ownershipService
                .CanManageVeterinarianAvailabilityAsync(
                    actor, veterinarianId, ct);

            if (!canManage)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.Forbidden,
                    "Bu veterinerin müsaitliğini düzenleme yetkiniz yok.");
            }

            var veterinarian = await _context.Veterinarians
                .Include(v => v.User)
                .Include(v => v.Clinic)
                .SingleOrDefaultAsync(v => v.Id == veterinarianId, ct);

            if (veterinarian == null)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.NotFound,
                    "Veteriner bulunamadı.");
            }

            var availability = await _context
                .VeterinarianAvailabilities
                .SingleOrDefaultAsync(a =>
                    a.Id == availabilityId &&
                    a.VeterinarianId == veterinarianId, ct);

            if (availability == null)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.NotFound,
                    "Müsaitlik kaydı bulunamadı.");
            }

            // Gün, saat, klinik ve vardiya çakışma kontrolü.
            var validationResult = await ValidateAvailabilityAsync(
                veterinarian, model, availabilityId);

            if (!validationResult.Succeeded)
            {
                return validationResult;
            }

            if (model.DayOfWeek is not DayOfWeek day ||
                model.StartTime is not TimeOnly startTime ||
                model.EndTime is not TimeOnly endTime)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.ValidationError,
                    "Gün ve saat bilgileri zorunludur.");
            }

            // Mevcut randevuların etkilenmesini önle.
            var appointmentResult =
                await ValidateAppointmentProtectionAsync(
                    veterinarian, availability, model);

            if (!appointmentResult.Succeeded)
            {
                return appointmentResult;
            }

            availability.DayOfWeek = day;
            availability.StartTime = startTime;
            availability.EndTime = endTime;
            availability.IsAvailable = model.IsAvailable;

            await _context.SaveChangesAsync(ct);

            return ServiceResult.Success();
        });
    }

    // Veteriner müsaitlik kaydını silme.
    public async Task<ServiceResult> DeleteAvailabilityAsync(
        ClaimsPrincipal actor,
        int veterinarianId,
        int availabilityId)
    {
        if (actor.Identity?.IsAuthenticated != true)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Unauthorized,
                "Oturum açmanız gerekiyor.");
        }

        return await SqliteWriteTransactionHelper.ExecuteAsync(_context, async ct =>
        {
            bool canManage = await _ownershipService
                .CanManageVeterinarianAvailabilityAsync(
                    actor, veterinarianId, ct);

            if (!canManage)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.Forbidden,
                    "Bu veterinerin müsaitliğini silme yetkiniz yok.");
            }

            var veterinarian = await _context.Veterinarians
                .Include(v => v.User)
                .Include(v => v.Clinic)
                .SingleOrDefaultAsync(v => v.Id == veterinarianId, ct);

            if (veterinarian == null)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.NotFound,
                    "Veteriner bulunamadı.");
            }

            var availability = await _context
                .VeterinarianAvailabilities
                .SingleOrDefaultAsync(a =>
                    a.Id == availabilityId &&
                    a.VeterinarianId == veterinarianId, ct);

            if (availability == null)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.NotFound,
                    "Müsaitlik kaydı bulunamadı.");
            }

            // Silme işleminin mevcut randevulara etkisini kontrol et.
            var appointmentResult =
                await ValidateAppointmentProtectionAsync(
                    veterinarian, availability);

            if (!appointmentResult.Succeeded)
            {
                return appointmentResult;
            }

            _context.VeterinarianAvailabilities.Remove(availability);

            await _context.SaveChangesAsync(ct);

            return ServiceResult.Success();
        });
    }

}
