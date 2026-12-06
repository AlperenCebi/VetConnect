using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.DTOs;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Security;

namespace VetConnect.Web.Services;

// Hizmet bazlı randevu yoğunluğunu ve yalnızca Completed durumundaki randevuların
// kayıt anındaki hizmet ücreti (ServicePriceSnapshot) toplamını hesaplar.
public sealed class ReportService : IReportService
{
    private readonly ApplicationDbContext _dbContext;
    private readonly IResourceOwnershipService _ownershipService;

    public ReportService(
        ApplicationDbContext dbContext,
        IResourceOwnershipService ownershipService)
    {
        _dbContext = dbContext;
        _ownershipService = ownershipService;
    }

    public async Task<ServiceResult<ServiceReportResponseDto>> GetServiceReportAsync(
        ClaimsPrincipal actor,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var userId = _ownershipService.GetCurrentUserId(actor);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return ServiceResult<ServiceReportResponseDto>.Failure(
                ServiceStatusCode.Unauthorized,
                "Raporlara erişmek için oturum açmanız gerekmektedir.");
        }

        var userActive = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => (bool?)u.IsActive)
            .SingleOrDefaultAsync(cancellationToken);

        if (userActive != true)
        {
            return ServiceResult<ServiceReportResponseDto>.Failure(
                ServiceStatusCode.Unauthorized,
                "Kullanıcı hesabınız aktif değildir.");
        }

        if (!actor.IsInRole(AppRoles.Admin))
        {
            return ServiceResult<ServiceReportResponseDto>.Failure(
                ServiceStatusCode.Forbidden,
                "Hizmet raporlarına yalnızca Yönetici (Admin) rolü erişebilir.");
        }

        if (fromDate.HasValue && toDate.HasValue && fromDate.Value > toDate.Value)
        {
            return ServiceResult<ServiceReportResponseDto>.Failure(
                ServiceStatusCode.ValidationError,
                "Başlangıç tarihi (fromDate) bitiş tarihinden (toDate) büyük olamaz.");
        }

        var services = await _dbContext.Services
            .AsNoTracking()
            .Select(s => new
            {
                s.Id,
                s.Name,
                ClinicName = s.Clinic.Name
            })
            .ToListAsync(cancellationToken);

        var appointmentsQuery = _dbContext.Appointments.AsNoTracking();

        if (fromDate.HasValue)
        {
            var coarseFromUtc = DateTime.SpecifyKind(fromDate.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc).AddHours(-14);
            appointmentsQuery = appointmentsQuery.Where(a => a.StartTimeUtc >= coarseFromUtc);
        }

        if (toDate.HasValue)
        {
            var coarseToUtc = DateTime.SpecifyKind(toDate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc).AddHours(14);
            appointmentsQuery = appointmentsQuery.Where(a => a.StartTimeUtc < coarseToUtc);
        }

        // SQLite sağlayıcısı decimal kolonlarda sunucu tarafı SUM() işlemini desteklemez ve
        // REAL/double dönüşümü parasal tutarlarda yuvarlama hatası üretir.
        // Bu nedenle veritabanından yalnızca minimum kolonları (ServiceId, Status, PriceSnapshot, StartTimeUtc)
        // projekte edip kesin 128-bit C# decimal toplamını LINQ GroupBy ile hesaplıyoruz.
        var rawAppointments = await appointmentsQuery
            .Select(a => new
            {
                a.ServiceId,
                a.Status,
                a.ServicePriceSnapshot,
                a.StartTimeUtc,
                ClinicTimeZoneId = a.Service.Clinic.TimeZoneId
            })
            .ToListAsync(cancellationToken);

        var filteredAppointments = rawAppointments
            .Where(a =>
            {
                if (!fromDate.HasValue && !toDate.HasValue)
                {
                    return true;
                }

                var tz = AppointmentService.ResolveClinicTimeZone(a.ClinicTimeZoneId);
                var localDate = DateOnly.FromDateTime(
                    TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(a.StartTimeUtc, DateTimeKind.Utc), tz));

                if (fromDate.HasValue && localDate < fromDate.Value)
                {
                    return false;
                }

                if (toDate.HasValue && localDate > toDate.Value)
                {
                    return false;
                }

                return true;
            })
            .ToList();

        var groupedByService = filteredAppointments
            .GroupBy(a => a.ServiceId)
            .ToDictionary(
                g => g.Key,
                g => new
                {
                    TotalCount = g.Count(),
                    CompletedCount = g.Count(x => x.Status == AppointmentStatus.Completed),
                    // Yalnızca Completed durumundaki randevular toplam hizmet ücretine dahil edilir;
                    // Pending, Approved, Rejected ve Cancelled randevular hariç tutulur.
                    CompletedFeeTotal = g
                        .Where(x => x.Status == AppointmentStatus.Completed)
                        .Sum(x => x.ServicePriceSnapshot)
                });

        var reportItems = services
            .Select(s =>
            {
                var metrics = groupedByService.GetValueOrDefault(s.Id);
                return new ServiceReportItemDto
                {
                    ServiceId = s.Id,
                    ServiceName = s.Name,
                    ClinicName = s.ClinicName,
                    TotalAppointmentsCount = metrics?.TotalCount ?? 0,
                    CompletedAppointmentsCount = metrics?.CompletedCount ?? 0,
                    CompletedServicesFeeTotal = metrics?.CompletedFeeTotal ?? 0.00m
                };
            })
            .OrderByDescending(i => i.CompletedServicesFeeTotal)
            .ThenByDescending(i => i.TotalAppointmentsCount)
            .ThenBy(i => i.ServiceName)
            .ToList();

        return ServiceResult<ServiceReportResponseDto>.Success(new ServiceReportResponseDto
        {
            FromDate = fromDate,
            ToDate = toDate,
            TotalAppointmentsCount = reportItems.Sum(i => i.TotalAppointmentsCount),
            TotalCompletedAppointmentsCount = reportItems.Sum(i => i.CompletedAppointmentsCount),
            TotalCompletedServicesFee = reportItems.Sum(i => i.CompletedServicesFeeTotal),
            Services = reportItems
        });
    }
}
