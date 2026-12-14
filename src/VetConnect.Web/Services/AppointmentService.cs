using System.Data;
using System.Security.Claims;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Security;

namespace VetConnect.Web.Services;

// VetConnect randevu motorunun tek doğruluk kaynağıdır.
// Randevu oluşturma, uygun saat hesaplama, durum geçişleri, IDOR/sahiplik kontrolü ve
// SQLite veritabanı düzeyinde BEGIN IMMEDIATE tabanlı eş zamanlılık korumasını uygular.
public sealed class AppointmentService : IAppointmentService
{
    private const int SqliteBusyErrorCode = 5;
    private const int SqliteLockedErrorCode = 6;

    private readonly ApplicationDbContext _dbContext;
    private readonly IResourceOwnershipService _ownershipService;
    private readonly TimeProvider _timeProvider;
    private readonly AppointmentSchedulingOptions _options;
    private readonly ILogger<AppointmentService> _logger;

    public AppointmentService(
        ApplicationDbContext dbContext,
        IResourceOwnershipService ownershipService,
        TimeProvider timeProvider,
        IOptions<AppointmentSchedulingOptions> options,
        ILogger<AppointmentService> logger)
    {
        _dbContext = dbContext;
        _ownershipService = ownershipService;
        _timeProvider = timeProvider;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<ServiceResult<IReadOnlyList<AvailableVeterinarianSlotsDto>>> GetAvailableSlotsAsync(
        AvailableSlotQuery query,
        CancellationToken cancellationToken = default)
    {
        if (query.ServiceId <= 0)
        {
            return ServiceResult<IReadOnlyList<AvailableVeterinarianSlotsDto>>.Failure(
                ServiceStatusCode.ValidationError,
                "Geçerli bir hizmet seçilmelidir.");
        }

        var slotStepMinutes = Math.Clamp(_options.SlotStepMinutes, 5, 60);

        var service = await _dbContext.Services
            .AsNoTracking()
            .Include(s => s.Clinic)
            .SingleOrDefaultAsync(s => s.Id == query.ServiceId && s.IsActive && s.Clinic.IsActive, cancellationToken);

        if (service is null)
        {
            return ServiceResult<IReadOnlyList<AvailableVeterinarianSlotsDto>>.Failure(
                ServiceStatusCode.NotFound,
                "Seçilen aktif hizmet bulunamadı.");
        }

        var timeZone = ResolveClinicTimeZone(service.Clinic.TimeZoneId);
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var clinicToday = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(nowUtc, timeZone));

        // Geçmiş takvim günleri için boş saat üretmiyoruz.
        if (query.Date < clinicToday)
        {
            return ServiceResult<IReadOnlyList<AvailableVeterinarianSlotsDto>>.Success([]);
        }

        var workingHour = await _dbContext.ClinicWorkingHours
            .AsNoTracking()
            .SingleOrDefaultAsync(
                h => h.ClinicId == service.ClinicId && h.DayOfWeek == query.Date.DayOfWeek,
                cancellationToken);

        if (workingHour is null || workingHour.IsClosed || !workingHour.OpenTime.HasValue || !workingHour.CloseTime.HasValue)
        {
            return ServiceResult<IReadOnlyList<AvailableVeterinarianSlotsDto>>.Success([]);
        }

        var vetsQuery = _dbContext.Veterinarians
            .AsNoTracking()
            .Include(v => v.User)
            .Include(v => v.Availabilities.Where(a => a.DayOfWeek == query.Date.DayOfWeek && a.IsAvailable))
            .Where(v =>
                v.IsActive &&
                v.User.IsActive &&
                v.ClinicId == service.ClinicId &&
                v.VeterinarianServices.Any(vs => vs.ServiceId == service.Id));

        if (query.VeterinarianId.HasValue)
        {
            vetsQuery = vetsQuery.Where(v => v.Id == query.VeterinarianId.Value);
        }

        var veterinarians = await vetsQuery
            .OrderBy(v => v.User.FullName)
            .ToListAsync(cancellationToken);

        if (veterinarians.Count == 0)
        {
            return ServiceResult<IReadOnlyList<AvailableVeterinarianSlotsDto>>.Success([]);
        }

        var dayStartUtc = ConvertClinicLocalToUtc(query.Date, TimeOnly.MinValue, timeZone);
        var dayEndUtc = ConvertClinicLocalToUtc(query.Date.AddDays(1), TimeOnly.MinValue, timeZone);
        var vetIds = veterinarians.Select(v => v.Id).ToList();

        // Yalnızca Pending ve Approved durumundaki randevular zaman dilimini aktif olarak tutar.
        // Rejected ve Cancelled randevular saat hesaplamasında boş kabul edilir.
        var activeAppointments = await _dbContext.Appointments
            .AsNoTracking()
            .Where(a =>
                vetIds.Contains(a.VeterinarianId) &&
                (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Approved) &&
                a.StartTimeUtc < dayEndUtc &&
                a.EndTimeUtc > dayStartUtc)
            .Select(a => new
            {
                a.VeterinarianId,
                a.StartTimeUtc,
                a.EndTimeUtc
            })
            .ToListAsync(cancellationToken);

        var appointmentsByVet = activeAppointments
            .GroupBy(a => a.VeterinarianId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var results = new List<AvailableVeterinarianSlotsDto>();

        foreach (var vet in veterinarians)
        {
            var vetSlots = new List<AvailableTimeSlotDto>();
            var existingForVet = appointmentsByVet.GetValueOrDefault(vet.Id);

            foreach (var availability in vet.Availabilities.OrderBy(a => a.StartTime))
            {
                // Veterinerin vardiyası ile kliniğin o günkü açık saat aralığının kesişimini alıyoruz.
                var effectiveStart = availability.StartTime > workingHour.OpenTime.Value
                    ? availability.StartTime
                    : workingHour.OpenTime.Value;
                var effectiveEnd = availability.EndTime < workingHour.CloseTime.Value
                    ? availability.EndTime
                    : workingHour.CloseTime.Value;

                if (effectiveStart >= effectiveEnd)
                {
                    continue;
                }

                var cursor = query.Date.ToDateTime(effectiveStart);
                var windowEnd = query.Date.ToDateTime(effectiveEnd);

                // Hizmetin bütün süresi (Service.DurationMinutes) çalışma ve müsaitlik sınırına sığmalıdır.
                while (cursor.AddMinutes(service.DurationMinutes) <= windowEnd)
                {
                    var candidateEndLocal = cursor.AddMinutes(service.DurationMinutes);
                    var candidateStartUtc = ConvertClinicLocalDateTimeToUtc(cursor, timeZone);
                    var candidateEndUtc = ConvertClinicLocalDateTimeToUtc(candidateEndLocal, timeZone);

                    if (candidateStartUtc > nowUtc)
                    {
                        var hasOverlap = existingForVet is not null && existingForVet.Any(existing =>
                            existing.StartTimeUtc < candidateEndUtc &&
                            existing.EndTimeUtc > candidateStartUtc);

                        if (!hasOverlap)
                        {
                            vetSlots.Add(new AvailableTimeSlotDto
                            {
                                StartTimeLocal = TimeOnly.FromDateTime(cursor),
                                EndTimeLocal = TimeOnly.FromDateTime(candidateEndLocal),
                                StartTimeUtc = candidateStartUtc,
                                EndTimeUtc = candidateEndUtc
                            });
                        }
                    }

                    cursor = cursor.AddMinutes(slotStepMinutes);
                }
            }

            if (vetSlots.Count > 0)
            {
                results.Add(new AvailableVeterinarianSlotsDto
                {
                    VeterinarianId = vet.Id,
                    VeterinarianName = vet.User.FullName,
                    Title = vet.Title,
                    ClinicId = service.ClinicId,
                    ClinicName = service.Clinic.Name,
                    TimeZoneId = service.Clinic.TimeZoneId,
                    Slots = vetSlots
                });
            }
        }

        return ServiceResult<IReadOnlyList<AvailableVeterinarianSlotsDto>>.Success(results);
    }

    public async Task<ServiceResult<AppointmentDetailsDto>> CreateAppointmentAsync(
        ClaimsPrincipal actor,
        CreateAppointmentRequest request,
        CancellationToken cancellationToken = default)
    {
        var actorCheck = await EnsureAuthenticatedActiveUserAsync<AppointmentDetailsDto>(actor, cancellationToken);
        if (actorCheck.Error is not null)
        {
            return actorCheck.Error;
        }

        // Randevu yalnızca Üye (kendi hayvanı için) veya Admin rolü tarafından oluşturulabilir.
        if (!actor.IsInRole(AppRoles.Member) && !actor.IsInRole(AppRoles.Admin))
        {
            return ServiceResult<AppointmentDetailsDto>.Failure(
                ServiceStatusCode.Forbidden,
                "Randevu oluşturmak için Üye veya Yönetici yetkisi gereklidir.");
        }

        var requestedStartUtc = NormalizeToUtc(request.StartTimeUtc);
        var ownerNotes = NormalizeOptionalText(request.OwnerNotes, 500);

        // Aktif hayvan/sahiplik doğrulaması, çakışma kontrolü ve INSERT işlemi veritabanı düzeyinde
        // BEGIN IMMEDIATE transaction içinde atomik yürütülür; böylece eş zamanlı hayvan pasifleştirme
        // veya paralel randevu isteklerinde pasif hayvana aktif randevu oluşması (TOCTOU) engellenir.
        var createdResult = await ExecuteSerializedWriteAsync(async ct =>
        {
            var pet = await _dbContext.Pets
                .AsNoTracking()
                .SingleOrDefaultAsync(p => p.Id == request.PetId, ct);

            if (pet is null || !pet.IsActive)
            {
                return ServiceResult<int>.Failure(
                    ServiceStatusCode.NotFound,
                    "Seçilen aktif evcil hayvan bulunamadı.");
            }

            // Hayvanın giriş yapan kullanıcıya ait olup olmadığını merkezi sahiplik servisiyle doğruluyoruz.
            // Böylece bir üye başka bir üyenin PetId değerini göndererek izinsiz randevu oluşturamaz.
            if (!await _ownershipService.CanBookAppointmentForPetAsync(actor, pet.Id, ct))
            {
                return ServiceResult<int>.Failure(
                    ServiceStatusCode.Forbidden,
                    "Yalnızca kendi evcil hayvanlarınız için randevu oluşturabilirsiniz.");
            }

            var validation = await ValidateScheduleAndConflictsAsync(
                petId: pet.Id,
                veterinarianId: request.VeterinarianId,
                serviceId: request.ServiceId,
                requestedStartUtc: requestedStartUtc,
                excludeAppointmentId: null,
                cancellationToken: ct);

            if (!validation.Succeeded || validation.Data is null)
            {
                return ServiceResult<int>.Failure(
                    validation.StatusCode,
                    validation.ErrorMessage ?? "Randevu doğrulaması başarısız oldu.",
                    validation.Errors);
            }

            var validated = validation.Data;
            var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;

            // Hizmet ücreti, süresi ve başlangıç durumu (Pending) istemciden değil,
            // doğrudan doğrulanmış veritabanı kaydından snapshot olarak doldurulur.
            var appointment = new Appointment
            {
                PetId = pet.Id,
                VeterinarianId = validated.Veterinarian.Id,
                ServiceId = validated.Service.Id,
                StartTimeUtc = requestedStartUtc,
                EndTimeUtc = validated.EndTimeUtc,
                ServiceDurationMinutesSnapshot = validated.Service.DurationMinutes,
                ServicePriceSnapshot = validated.Service.Price,
                Status = AppointmentStatus.Pending,
                OwnerNotes = ownerNotes,
                CreatedAtUtc = nowUtc
            };

            _dbContext.Appointments.Add(appointment);
            await _dbContext.SaveChangesAsync(ct);

            return ServiceResult<int>.Success(appointment.Id);
        }, cancellationToken);

        if (!createdResult.Succeeded)
        {
            return ServiceResult<AppointmentDetailsDto>.Failure(
                createdResult.StatusCode,
                createdResult.ErrorMessage ?? "Randevu oluşturulamadı.",
                createdResult.Errors);
        }

        return await GetAppointmentByIdAsync(actor, createdResult.Data, cancellationToken);
    }

    public async Task<ServiceResult<IReadOnlyList<AppointmentDetailsDto>>> GetAppointmentsAsync(
        ClaimsPrincipal actor,
        AppointmentFilter? filter = null,
        CancellationToken cancellationToken = default)
    {
        var actorCheck = await EnsureAuthenticatedActiveUserAsync<IReadOnlyList<AppointmentDetailsDto>>(actor, cancellationToken);
        if (actorCheck.Error is not null)
        {
            return actorCheck.Error;
        }

        var userId = actorCheck.UserId!;
        var isAdmin = actor.IsInRole(AppRoles.Admin);
        var currentVetId = await _ownershipService.GetCurrentVeterinarianIdAsync(actor, cancellationToken);

        var query = BuildAppointmentReadQuery();

        // Kullanıcı rolüne göre veri kapsamını doğrudan veritabanı sorgusunda daraltıyoruz.
        // Böylece yetkisiz kayıtlar uygulama belleğine dahi çekilmez.
        if (!isAdmin)
        {
            if (currentVetId.HasValue)
            {
                query = query.Where(a => a.VeterinarianId == currentVetId.Value || a.Pet.OwnerId == userId);
            }
            else
            {
                query = query.Where(a => a.Pet.OwnerId == userId);
            }
        }

        if (filter is not null)
        {
            if (filter.Status.HasValue)
            {
                query = query.Where(a => a.Status == filter.Status.Value);
            }

            if (filter.PetId.HasValue)
            {
                query = query.Where(a => a.PetId == filter.PetId.Value);
            }

            if (filter.VeterinarianId.HasValue)
            {
                query = query.Where(a => a.VeterinarianId == filter.VeterinarianId.Value);
            }

            if (filter.FromDate.HasValue)
            {
                var fromUtc = DateTime.SpecifyKind(filter.FromDate.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc).AddHours(-14);
                query = query.Where(a => a.StartTimeUtc >= fromUtc);
            }

            if (filter.ToDate.HasValue)
            {
                var toUtc = DateTime.SpecifyKind(filter.ToDate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc).AddHours(14);
                query = query.Where(a => a.StartTimeUtc < toUtc);
            }
        }

        var entities = await query
            .OrderByDescending(a => a.StartTimeUtc)
            .ToListAsync(cancellationToken);

        var items = entities
            .Select(a => MapToDetailsDto(a, userId, isAdmin, currentVetId))
            .Where(dto =>
            {
                if (filter?.FromDate is DateOnly from && DateOnly.FromDateTime(dto.StartTimeLocal) < from)
                {
                    return false;
                }

                if (filter?.ToDate is DateOnly to && DateOnly.FromDateTime(dto.StartTimeLocal) > to)
                {
                    return false;
                }

                return true;
            })
            .ToList();

        return ServiceResult<IReadOnlyList<AppointmentDetailsDto>>.Success(items);
    }

    public async Task<ServiceResult<AppointmentDetailsDto>> GetAppointmentByIdAsync(
        ClaimsPrincipal actor,
        int appointmentId,
        CancellationToken cancellationToken = default)
    {
        var actorCheck = await EnsureAuthenticatedActiveUserAsync<AppointmentDetailsDto>(actor, cancellationToken);
        if (actorCheck.Error is not null)
        {
            return actorCheck.Error;
        }

        var appointment = await BuildAppointmentReadQuery()
            .SingleOrDefaultAsync(a => a.Id == appointmentId, cancellationToken);

        if (appointment is null)
        {
            return ServiceResult<AppointmentDetailsDto>.Failure(
                ServiceStatusCode.NotFound,
                "Randevu kaydı bulunamadı.");
        }

        if (!await _ownershipService.CanViewAppointmentAsync(actor, appointmentId, cancellationToken))
        {
            return ServiceResult<AppointmentDetailsDto>.Failure(
                ServiceStatusCode.Forbidden,
                "Bu randevuyu görüntüleme yetkiniz bulunmamaktadır.");
        }

        var isAdmin = actor.IsInRole(AppRoles.Admin);
        var currentVetId = await _ownershipService.GetCurrentVeterinarianIdAsync(actor, cancellationToken);

        return ServiceResult<AppointmentDetailsDto>.Success(
            MapToDetailsDto(appointment, actorCheck.UserId!, isAdmin, currentVetId));
    }

    public async Task<ServiceResult<AppointmentDetailsDto>> UpdateAppointmentAsync(
        ClaimsPrincipal actor,
        int appointmentId,
        UpdateAppointmentRequest request,
        CancellationToken cancellationToken = default)
    {
        var actorCheck = await EnsureAuthenticatedActiveUserAsync<AppointmentDetailsDto>(actor, cancellationToken);
        if (actorCheck.Error is not null)
        {
            return actorCheck.Error;
        }

        var requestedStartUtc = NormalizeToUtc(request.StartTimeUtc);
        var ownerNotes = NormalizeOptionalText(request.OwnerNotes, 500);

        var updateResult = await ExecuteSerializedWriteAsync(async ct =>
        {
            var appointment = await _dbContext.Appointments
                .Include(a => a.Pet)
                .SingleOrDefaultAsync(a => a.Id == appointmentId, ct);

            if (appointment is null)
            {
                return ServiceResult<int>.Failure(
                    ServiceStatusCode.NotFound,
                    "Güncellenecek randevu bulunamadı.");
            }

            // Randevu içeriği yalnızca randevunun sahibi olan Üye veya Admin tarafından güncellenebilir.
            if (!await _ownershipService.CanBookAppointmentForPetAsync(actor, appointment.PetId, ct))
            {
                return ServiceResult<int>.Failure(
                    ServiceStatusCode.Forbidden,
                    "Bu randevuyu düzenleme yetkiniz bulunmamaktadır.");
            }

            // Onaylanmış, tamamlanmış, reddedilmiş veya iptal edilmiş randevuların saat/hizmet
            // bilgileri doğrudan değiştirilemez; bu kural takvim ve tıbbi kayıt tutarlılığını korur.
            if (appointment.Status != AppointmentStatus.Pending)
            {
                return ServiceResult<int>.Failure(
                    ServiceStatusCode.Conflict,
                    "Yalnızca onay bekleyen (Pending) randevular düzenlenebilir.");
            }

            // Güncelleme sırasında randevunun kendi mevcut kaydıyla çakışmasını engellemek için
            // excludeAppointmentId parametresiyle kendi ID'sini hariç tutuyoruz.
            var validation = await ValidateScheduleAndConflictsAsync(
                petId: appointment.PetId,
                veterinarianId: request.VeterinarianId,
                serviceId: request.ServiceId,
                requestedStartUtc: requestedStartUtc,
                excludeAppointmentId: appointment.Id,
                cancellationToken: ct);

            if (!validation.Succeeded || validation.Data is null)
            {
                return ServiceResult<int>.Failure(
                    validation.StatusCode,
                    validation.ErrorMessage ?? "Randevu güncelleme doğrulaması başarısız oldu.",
                    validation.Errors);
            }

            var validated = validation.Data;
            appointment.VeterinarianId = validated.Veterinarian.Id;
            appointment.ServiceId = validated.Service.Id;
            appointment.StartTimeUtc = requestedStartUtc;
            appointment.EndTimeUtc = validated.EndTimeUtc;
            appointment.ServiceDurationMinutesSnapshot = validated.Service.DurationMinutes;
            appointment.ServicePriceSnapshot = validated.Service.Price;
            appointment.OwnerNotes = ownerNotes;

            await _dbContext.SaveChangesAsync(ct);
            return ServiceResult<int>.Success(appointment.Id);
        }, cancellationToken);

        if (!updateResult.Succeeded)
        {
            return ServiceResult<AppointmentDetailsDto>.Failure(
                updateResult.StatusCode,
                updateResult.ErrorMessage ?? "Randevu güncellenemedi.",
                updateResult.Errors);
        }

        return await GetAppointmentByIdAsync(actor, appointmentId, cancellationToken);
    }

    public Task<ServiceResult<AppointmentDetailsDto>> ApproveAppointmentAsync(
        ClaimsPrincipal actor,
        int appointmentId,
        CancellationToken cancellationToken = default)
    {
        return TransitionStatusAsync(
            actor,
            appointmentId,
            targetStatus: AppointmentStatus.Approved,
            reason: null,
            authorizationCheck: (u, id, ct) => _ownershipService.CanDecideAppointmentAsync(u, id, ct),
            forbiddenMessage: "Bu randevuyu onaylama yetkiniz bulunmamaktadır.",
            cancellationToken: cancellationToken);
    }

    public Task<ServiceResult<AppointmentDetailsDto>> RejectAppointmentAsync(
        ClaimsPrincipal actor,
        int appointmentId,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        return TransitionStatusAsync(
            actor,
            appointmentId,
            targetStatus: AppointmentStatus.Rejected,
            reason: reason,
            authorizationCheck: (u, id, ct) => _ownershipService.CanDecideAppointmentAsync(u, id, ct),
            forbiddenMessage: "Bu randevuyu reddetme yetkiniz bulunmamaktadır.",
            cancellationToken: cancellationToken);
    }

    public Task<ServiceResult<AppointmentDetailsDto>> CancelAppointmentAsync(
        ClaimsPrincipal actor,
        int appointmentId,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        return TransitionStatusAsync(
            actor,
            appointmentId,
            targetStatus: AppointmentStatus.Cancelled,
            reason: reason,
            authorizationCheck: (u, id, ct) => _ownershipService.CanCancelAppointmentAsync(u, id, ct),
            forbiddenMessage: "Bu randevuyu iptal etme yetkiniz bulunmamaktadır.",
            cancellationToken: cancellationToken);
    }

    public Task<ServiceResult<AppointmentDetailsDto>> CompleteAppointmentAsync(
        ClaimsPrincipal actor,
        int appointmentId,
        CancellationToken cancellationToken = default)
    {
        return TransitionStatusAsync(
            actor,
            appointmentId,
            targetStatus: AppointmentStatus.Completed,
            reason: null,
            authorizationCheck: (u, id, ct) => _ownershipService.CanDecideAppointmentAsync(u, id, ct),
            forbiddenMessage: "Bu randevuyu tamamlandı olarak işaretleme yetkiniz bulunmamaktadır.",
            cancellationToken: cancellationToken);
    }

    public async Task<ServiceResult> DeleteAppointmentAsync(
        ClaimsPrincipal actor,
        int appointmentId,
        CancellationToken cancellationToken = default)
    {
        var actorCheck = await EnsureAuthenticatedActiveUserAsync<bool>(actor, cancellationToken);
        if (actorCheck.Error is not null)
        {
            return ServiceResult.Failure(
                actorCheck.Error.StatusCode,
                actorCheck.Error.ErrorMessage ?? "Oturum doğrulanamadı.");
        }

        // Fiziksel silme yalnızca Yönetici (Admin) rolüne açıktır; Üye ve Veterinerler
        // günlük operasyonlarda iptal (Cancel) akışını kullanmalıdır.
        if (!actor.IsInRole(AppRoles.Admin))
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Forbidden,
                "Randevu silme işlemi yalnızca Yönetici (Admin) rolü tarafından yapılabilir.");
        }

        var result = await ExecuteSerializedWriteAsync(async ct =>
        {
            var appointment = await _dbContext.Appointments
                .SingleOrDefaultAsync(a => a.Id == appointmentId, ct);

            if (appointment is null)
            {
                return ServiceResult<bool>.Failure(
                    ServiceStatusCode.NotFound,
                    "Silinecek randevu kaydı bulunamadı.");
            }

            // Tamamlanmış veya üzerine muayene/tanı/tedavi notu girilmiş tıbbi kayıtların
            // fiziksel silinmesini engelleyerek hasta geçmişi bütünlüğünü koruyoruz.
            var hasMedicalHistory =
                appointment.Status == AppointmentStatus.Completed ||
                !string.IsNullOrWhiteSpace(appointment.ExaminationNotes) ||
                !string.IsNullOrWhiteSpace(appointment.Diagnosis) ||
                !string.IsNullOrWhiteSpace(appointment.TreatmentPlan);

            if (hasMedicalHistory)
            {
                return ServiceResult<bool>.Failure(
                    ServiceStatusCode.Conflict,
                    "Tamamlanmış veya muayene kaydı içeren randevular tıbbi geçmişi korumak amacıyla silinemez.");
            }

            _dbContext.Appointments.Remove(appointment);
            await _dbContext.SaveChangesAsync(ct);
            return ServiceResult<bool>.Success(true);
        }, cancellationToken);

        return result.Succeeded
            ? ServiceResult.Success()
            : ServiceResult.Failure(result.StatusCode, result.ErrorMessage ?? "Randevu silinemedi.", result.Errors);
    }

    private async Task<ServiceResult<AppointmentDetailsDto>> TransitionStatusAsync(
        ClaimsPrincipal actor,
        int appointmentId,
        AppointmentStatus targetStatus,
        string? reason,
        Func<ClaimsPrincipal, int, CancellationToken, Task<bool>> authorizationCheck,
        string forbiddenMessage,
        CancellationToken cancellationToken)
    {
        var actorCheck = await EnsureAuthenticatedActiveUserAsync<AppointmentDetailsDto>(actor, cancellationToken);
        if (actorCheck.Error is not null)
        {
            return actorCheck.Error;
        }

        var normalizedReason = NormalizeOptionalText(reason, 300);

        var transitionResult = await ExecuteSerializedWriteAsync(async ct =>
        {
            var appointment = await _dbContext.Appointments
                .SingleOrDefaultAsync(a => a.Id == appointmentId, ct);

            if (appointment is null)
            {
                return ServiceResult<int>.Failure(
                    ServiceStatusCode.NotFound,
                    "Randevu kaydı bulunamadı.");
            }

            if (!await authorizationCheck(actor, appointmentId, ct))
            {
                return ServiceResult<int>.Failure(
                    ServiceStatusCode.Forbidden,
                    forbiddenMessage);
            }

            if (!IsValidStatusTransition(appointment.Status, targetStatus))
            {
                return ServiceResult<int>.Failure(
                    ServiceStatusCode.Conflict,
                    $"'{GetStatusDisplayName(appointment.Status)}' durumundaki bir randevu '{GetStatusDisplayName(targetStatus)}' durumuna geçirilemez.");
            }

            appointment.Status = targetStatus;
            if (targetStatus is AppointmentStatus.Rejected or AppointmentStatus.Cancelled)
            {
                appointment.CancellationReason = normalizedReason;
            }

            await _dbContext.SaveChangesAsync(ct);
            return ServiceResult<int>.Success(appointment.Id);
        }, cancellationToken);

        if (!transitionResult.Succeeded)
        {
            return ServiceResult<AppointmentDetailsDto>.Failure(
                transitionResult.StatusCode,
                transitionResult.ErrorMessage ?? "Randevu durumu güncellenemedi.",
                transitionResult.Errors);
        }

        return await GetAppointmentByIdAsync(actor, appointmentId, cancellationToken);
    }

    // Randevu durum makinesindeki izinli geçişleri tek yerde tanımlıyoruz.
    // Completed, Rejected ve Cancelled son (terminal) durumlardır; yeniden etkinleştirilemez.
    public static bool IsValidStatusTransition(AppointmentStatus current, AppointmentStatus target) => (current, target) switch
    {
        (AppointmentStatus.Pending, AppointmentStatus.Approved) => true,
        (AppointmentStatus.Pending, AppointmentStatus.Rejected) => true,
        (AppointmentStatus.Pending, AppointmentStatus.Cancelled) => true,
        (AppointmentStatus.Approved, AppointmentStatus.Completed) => true,
        (AppointmentStatus.Approved, AppointmentStatus.Cancelled) => true,
        _ => false
    };

    public static string GetStatusDisplayName(AppointmentStatus status) => status switch
    {
        AppointmentStatus.Pending => "Onay Bekliyor",
        AppointmentStatus.Approved => "Onaylandı",
        AppointmentStatus.Rejected => "Reddedildi",
        AppointmentStatus.Completed => "Tamamlandı",
        AppointmentStatus.Cancelled => "İptal Edildi",
        _ => status.ToString()
    };

    private async Task<ServiceResult<ValidatedScheduleData>> ValidateScheduleAndConflictsAsync(
        int petId,
        int veterinarianId,
        int serviceId,
        DateTime requestedStartUtc,
        int? excludeAppointmentId,
        CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        if (requestedStartUtc <= nowUtc)
        {
            return ServiceResult<ValidatedScheduleData>.Failure(
                ServiceStatusCode.ValidationError,
                "Geçmiş bir tarih veya saat için randevu oluşturulamaz.");
        }

        var service = await _dbContext.Services
            .AsNoTracking()
            .Include(s => s.Clinic)
            .SingleOrDefaultAsync(s => s.Id == serviceId && s.IsActive && s.Clinic.IsActive, cancellationToken);

        if (service is null)
        {
            return ServiceResult<ValidatedScheduleData>.Failure(
                ServiceStatusCode.NotFound,
                "Seçilen hizmet mevcut değil veya aktif değildir.");
        }

        var veterinarian = await _dbContext.Veterinarians
            .AsNoTracking()
            .Include(v => v.User)
            .SingleOrDefaultAsync(v => v.Id == veterinarianId, cancellationToken);

        if (veterinarian is null || !veterinarian.IsActive || !veterinarian.User.IsActive)
        {
            return ServiceResult<ValidatedScheduleData>.Failure(
                ServiceStatusCode.ValidationError,
                "Seçilen veteriner hekim mevcut değil veya şu anda aktif değildir.");
        }

        if (veterinarian.ClinicId != service.ClinicId)
        {
            return ServiceResult<ValidatedScheduleData>.Failure(
                ServiceStatusCode.ValidationError,
                "Seçilen veteriner hekim bu hizmetin sunulduğu klinikte görev yapmamaktadır.");
        }

        var providesService = await _dbContext.VeterinarianServices
            .AsNoTracking()
            .AnyAsync(vs => vs.VeterinarianId == veterinarian.Id && vs.ServiceId == service.Id, cancellationToken);

        if (!providesService)
        {
            return ServiceResult<ValidatedScheduleData>.Failure(
                ServiceStatusCode.ValidationError,
                "Seçilen veteriner hekim bu hizmeti vermemektedir.");
        }

        // Randevunun bitiş saatini istemciden gelen süreye göre değil,
        // veritabanındaki gerçek hizmet süresine göre hesaplıyoruz.
        var requestedEndUtc = requestedStartUtc.AddMinutes(service.DurationMinutes);

        var timeZone = ResolveClinicTimeZone(service.Clinic.TimeZoneId);
        var localStart = TimeZoneInfo.ConvertTimeFromUtc(requestedStartUtc, timeZone);
        var localEnd = TimeZoneInfo.ConvertTimeFromUtc(requestedEndUtc, timeZone);

        if (localStart.Date != localEnd.Date)
        {
            return ServiceResult<ValidatedScheduleData>.Failure(
                ServiceStatusCode.ValidationError,
                "Randevu süresi tek bir çalışma günü içinde tamamlanmalıdır.");
        }

        var localStartTime = TimeOnly.FromDateTime(localStart);
        var localEndTime = TimeOnly.FromDateTime(localEnd);

        var workingHour = await _dbContext.ClinicWorkingHours
            .AsNoTracking()
            .SingleOrDefaultAsync(
                h => h.ClinicId == service.ClinicId && h.DayOfWeek == localStart.DayOfWeek,
                cancellationToken);

        if (workingHour is null ||
            workingHour.IsClosed ||
            !workingHour.OpenTime.HasValue ||
            !workingHour.CloseTime.HasValue ||
            localStartTime < workingHour.OpenTime.Value ||
            localEndTime > workingHour.CloseTime.Value)
        {
            return ServiceResult<ValidatedScheduleData>.Failure(
                ServiceStatusCode.ValidationError,
                "Seçilen saat ve hizmet süresi kliniğin çalışma saatleri dışındadır.");
        }

        var availabilities = await _dbContext.VeterinarianAvailabilities
            .AsNoTracking()
            .Where(a =>
                a.VeterinarianId == veterinarian.Id &&
                a.DayOfWeek == localStart.DayOfWeek &&
                a.IsAvailable)
            .ToListAsync(cancellationToken);

        var fitsAvailability = availabilities.Any(a =>
            localStartTime >= a.StartTime && localEndTime <= a.EndTime);

        if (!fitsAvailability)
        {
            return ServiceResult<ValidatedScheduleData>.Failure(
                ServiceStatusCode.ValidationError,
                "Seçilen saat ve hizmet süresi veteriner hekimin müsaitlik aralığına sığmamaktadır.");
        }

        // Yeni randevunun zaman aralığı mevcut aktif randevunun (Pending veya Approved)
        // içine giriyorsa iki randevu arasında çakışma var demektir.
        // Bitiş saati ile başlangıç saati eşit olan ardışık randevular (< ve > sayesinde) çakışma sayılmaz.
        var vetConflict = await _dbContext.Appointments
            .AsNoTracking()
            .AnyAsync(existing =>
                existing.VeterinarianId == veterinarian.Id &&
                (!excludeAppointmentId.HasValue || existing.Id != excludeAppointmentId.Value) &&
                (existing.Status == AppointmentStatus.Pending || existing.Status == AppointmentStatus.Approved) &&
                existing.StartTimeUtc < requestedEndUtc &&
                existing.EndTimeUtc > requestedStartUtc,
                cancellationToken);

        if (vetConflict)
        {
            return ServiceResult<ValidatedScheduleData>.Failure(
                ServiceStatusCode.Conflict,
                "Seçilen veteriner hekimin bu zaman aralığında başka bir aktif randevusu bulunmaktadır.");
        }

        // Aynı evcil hayvanın fiziksel olarak aynı zaman diliminde farklı veterinerlerde
        // dahi olsa iki çakışan aktif randevuya sahip olmasını engelliyoruz.
        var petConflict = await _dbContext.Appointments
            .AsNoTracking()
            .AnyAsync(existing =>
                existing.PetId == petId &&
                (!excludeAppointmentId.HasValue || existing.Id != excludeAppointmentId.Value) &&
                (existing.Status == AppointmentStatus.Pending || existing.Status == AppointmentStatus.Approved) &&
                existing.StartTimeUtc < requestedEndUtc &&
                existing.EndTimeUtc > requestedStartUtc,
                cancellationToken);

        if (petConflict)
        {
            return ServiceResult<ValidatedScheduleData>.Failure(
                ServiceStatusCode.Conflict,
                "Bu evcil hayvanın seçilen zaman aralığında başka bir aktif randevusu bulunmaktadır.");
        }

        return ServiceResult<ValidatedScheduleData>.Success(
            new ValidatedScheduleData(service, veterinarian, requestedEndUtc));
    }

    // SQLite'ta eş zamanlı iki INSERT isteğinin birbirini görmeden aynı zaman aralığına kayıt
    // eklemesini (TOCTOU race condition) veritabanı düzeyinde engellemek için BEGIN IMMEDIATE
    // (deferred: false) kullanıyoruz. Yazma kilidi okuma aşamasından önce alındığı için
    // ikinci bağlantı birinci transaction commit olana kadar bekler ve güncel kaydı görür.
    private async Task<ServiceResult<T>> ExecuteSerializedWriteAsync<T>(
        Func<CancellationToken, Task<ServiceResult<T>>> operation,
        CancellationToken cancellationToken)
    {
        var maxAttempts = Math.Clamp(_options.MaxConcurrencyRetries, 1, 10);
        var baseDelayMs = Math.Clamp(_options.BusyRetryDelayMilliseconds, 5, 250);
        var busyTimeoutMs = Math.Clamp(_options.BusyTimeoutMilliseconds, 500, 30000);

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            var connection = _dbContext.Database.GetDbConnection();
            var openedHere = connection.State != ConnectionState.Open;

            try
            {
                if (openedHere)
                {
                    await connection.OpenAsync(cancellationToken);
                }

                if (connection is SqliteConnection sqliteConnection)
                {
                    await using (var pragmaCmd = sqliteConnection.CreateCommand())
                    {
                        pragmaCmd.CommandText = $"PRAGMA busy_timeout = {busyTimeoutMs};";
                        await pragmaCmd.ExecuteNonQueryAsync(cancellationToken);
                    }

                    await using var sqliteTransaction = sqliteConnection.BeginTransaction(
                        IsolationLevel.Serializable,
                        deferred: false);

                    await _dbContext.Database.UseTransactionAsync(sqliteTransaction, cancellationToken);

                    try
                    {
                        var result = await operation(cancellationToken);
                        if (result.Succeeded)
                        {
                            await sqliteTransaction.CommitAsync(cancellationToken);
                        }
                        else
                        {
                            await sqliteTransaction.RollbackAsync(cancellationToken);
                        }

                        return result;
                    }
                    catch
                    {
                        await sqliteTransaction.RollbackAsync(cancellationToken);
                        throw;
                    }
                    finally
                    {
                        await _dbContext.Database.UseTransactionAsync(null, cancellationToken);
                    }
                }
                else
                {
                    await using var tx = await _dbContext.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable,
                        cancellationToken);

                    var result = await operation(cancellationToken);
                    if (result.Succeeded)
                    {
                        await tx.CommitAsync(cancellationToken);
                    }
                    else
                    {
                        await tx.RollbackAsync(cancellationToken);
                    }

                    return result;
                }
            }
            catch (SqliteException ex) when (IsSqliteContention(ex) && attempt < maxAttempts)
            {
                _dbContext.ChangeTracker.Clear();
                var jitter = Random.Shared.Next(5, baseDelayMs + 10);
                _logger.LogWarning(
                    "SQLite eş zamanlı yazma kilidi çakışması (kod: {ErrorCode}), deneme {Attempt}/{MaxAttempts}.",
                    ex.SqliteErrorCode,
                    attempt,
                    maxAttempts);
                await Task.Delay(baseDelayMs * attempt + jitter, cancellationToken);
            }
            catch (SqliteException ex) when (IsSqliteContention(ex))
            {
                _dbContext.ChangeTracker.Clear();
                return ServiceResult<T>.Failure(
                    ServiceStatusCode.Conflict,
                    "Sistemde aynı anda yoğun randevu işlemi gerçekleşiyor. Lütfen birkaç saniye sonra tekrar deneyin.");
            }
            catch (DbUpdateConcurrencyException)
            {
                _dbContext.ChangeTracker.Clear();
                return ServiceResult<T>.Failure(
                    ServiceStatusCode.Conflict,
                    "Bu randevu eş zamanlı başka bir işlem tarafından güncellendi. Lütfen sayfayı yenileyip tekrar deneyin.");
            }
            finally
            {
                if (openedHere && connection.State == ConnectionState.Open)
                {
                    await connection.CloseAsync();
                }
            }
        }

        return ServiceResult<T>.Failure(
            ServiceStatusCode.Conflict,
            "Randevu işlemi eş zamanlı yoğunluk nedeniyle tamamlanamadı. Lütfen tekrar deneyin.");
    }

    private static bool IsSqliteContention(SqliteException ex)
        => ex.SqliteErrorCode is SqliteBusyErrorCode or SqliteLockedErrorCode;

    private async Task<(string? UserId, ServiceResult<T>? Error)> EnsureAuthenticatedActiveUserAsync<T>(
        ClaimsPrincipal? actor,
        CancellationToken cancellationToken)
    {
        var userId = _ownershipService.GetCurrentUserId(actor);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return (null, ServiceResult<T>.Failure(
                ServiceStatusCode.Unauthorized,
                "Bu işlem için oturum açmanız gerekmektedir."));
        }

        // API veya MCP gibi doğrudan servis çağrılarında da pasifleştirilmiş hesabın
        // işlem yapabilmesini engellemek için kullanıcının aktiflik durumunu doğruluyoruz.
        var isActive = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => (bool?)u.IsActive)
            .SingleOrDefaultAsync(cancellationToken);

        if (isActive != true)
        {
            return (null, ServiceResult<T>.Failure(
                ServiceStatusCode.Unauthorized,
                "Kullanıcı hesabınız aktif değildir."));
        }

        return (userId, null);
    }

    private IQueryable<Appointment> BuildAppointmentReadQuery()
    {
        return _dbContext.Appointments
            .AsNoTracking()
            .Include(a => a.Pet)
                .ThenInclude(p => p.Owner)
            .Include(a => a.Veterinarian)
                .ThenInclude(v => v.User)
            .Include(a => a.Service)
                .ThenInclude(s => s.Clinic);
    }

    private static AppointmentDetailsDto MapToDetailsDto(
        Appointment appointment,
        string currentUserId,
        bool isAdmin,
        int? currentVetId)
    {
        var timeZone = ResolveClinicTimeZone(appointment.Service.Clinic.TimeZoneId);
        var startUtc = DateTime.SpecifyKind(appointment.StartTimeUtc, DateTimeKind.Utc);
        var endUtc = DateTime.SpecifyKind(appointment.EndTimeUtc, DateTimeKind.Utc);

        var isOwner = appointment.Pet.OwnerId == currentUserId;
        var isAssignedVet = currentVetId.HasValue && currentVetId.Value == appointment.VeterinarianId;
        var canDecide = isAdmin || isAssignedVet;
        var canEdit = (isAdmin || isOwner) && appointment.Status == AppointmentStatus.Pending;
        var hasMedicalHistory =
            appointment.Status == AppointmentStatus.Completed ||
            !string.IsNullOrWhiteSpace(appointment.ExaminationNotes) ||
            !string.IsNullOrWhiteSpace(appointment.Diagnosis) ||
            !string.IsNullOrWhiteSpace(appointment.TreatmentPlan);

        return new AppointmentDetailsDto
        {
            Id = appointment.Id,
            PetId = appointment.PetId,
            PetName = appointment.Pet.Name,
            PetSpecies = appointment.Pet.Species,
            OwnerId = appointment.Pet.OwnerId,
            OwnerName = appointment.Pet.Owner.FullName,
            VeterinarianId = appointment.VeterinarianId,
            VeterinarianName = appointment.Veterinarian.User.FullName,
            VeterinarianTitle = appointment.Veterinarian.Title,
            ClinicId = appointment.Service.ClinicId,
            ClinicName = appointment.Service.Clinic.Name,
            TimeZoneId = appointment.Service.Clinic.TimeZoneId,
            ServiceId = appointment.ServiceId,
            ServiceName = appointment.Service.Name,
            StartTimeUtc = startUtc,
            EndTimeUtc = endUtc,
            StartTimeLocal = TimeZoneInfo.ConvertTimeFromUtc(startUtc, timeZone),
            EndTimeLocal = TimeZoneInfo.ConvertTimeFromUtc(endUtc, timeZone),
            ServiceDurationMinutesSnapshot = appointment.ServiceDurationMinutesSnapshot,
            ServicePriceSnapshot = appointment.ServicePriceSnapshot,
            Status = appointment.Status,
            OwnerNotes = appointment.OwnerNotes,
            ExaminationNotes = appointment.ExaminationNotes,
            Diagnosis = appointment.Diagnosis,
            TreatmentPlan = appointment.TreatmentPlan,
            CancellationReason = appointment.CancellationReason,
            CreatedAtUtc = appointment.CreatedAtUtc,
            UpdatedAtUtc = appointment.UpdatedAtUtc,
            CanEdit = canEdit,
            CanApprove = canDecide && IsValidStatusTransition(appointment.Status, AppointmentStatus.Approved),
            CanReject = canDecide && IsValidStatusTransition(appointment.Status, AppointmentStatus.Rejected),
            CanCancel = (isAdmin || isOwner || isAssignedVet) && IsValidStatusTransition(appointment.Status, AppointmentStatus.Cancelled),
            CanComplete = canDecide && IsValidStatusTransition(appointment.Status, AppointmentStatus.Completed),
            CanDelete = isAdmin && !hasMedicalHistory
        };
    }

    public static TimeZoneInfo ResolveClinicTimeZone(string? timeZoneId)
    {
        if (!string.IsNullOrWhiteSpace(timeZoneId) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var resolved))
        {
            return resolved;
        }

        if (TimeZoneInfo.TryFindSystemTimeZoneById("Europe/Istanbul", out var istanbul))
        {
            return istanbul;
        }

        if (TimeZoneInfo.TryFindSystemTimeZoneById("Turkey Standard Time", out var turkey))
        {
            return turkey;
        }

        return TimeZoneInfo.Utc;
    }

    public static DateTime ConvertClinicLocalToUtc(DateOnly date, TimeOnly localTime, TimeZoneInfo timeZone)
    {
        var unspecified = DateTime.SpecifyKind(date.ToDateTime(localTime), DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(unspecified, timeZone);
    }

    private static DateTime ConvertClinicLocalDateTimeToUtc(DateTime localDateTime, TimeZoneInfo timeZone)
    {
        var unspecified = DateTime.SpecifyKind(localDateTime, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(unspecified, timeZone);
    }

    private static DateTime NormalizeToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private static string? NormalizeOptionalText(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    private sealed record ValidatedScheduleData(Service Service, Veterinarian Veterinarian, DateTime EndTimeUtc);
}
