using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.ViewModels.Admin;
using VetConnect.Web.Security;

namespace VetConnect.Web.Services;

public class AdminDashboardService
{
    private readonly ApplicationDbContext _context;
    private readonly IReportService _reportService;

    public AdminDashboardService(
        ApplicationDbContext context,
        IReportService reportService)
    {
        _context = context;
        _reportService = reportService;
    }

    public async Task<ServiceResult<AdminDashboardViewModel>>
        GetDashboardAsync(ClaimsPrincipal actor)
    {
        // Mevcut rapor servisi üzerinden yetki kontrolü yapılıyor
        // ve randevu istatistikleri tekrar hesaplanmadan alınıyor.
        var reportResult = await _reportService
            .GetServiceReportAsync(actor);

        if (!reportResult.Succeeded || reportResult.Data is null)
        {
            return ServiceResult<AdminDashboardViewModel>.Failure(
                reportResult.StatusCode,
                reportResult.ErrorMessage ??
                    "Yönetim paneli bilgileri alınamadı.");
        }

        var report = reportResult.Data;

        var model = new AdminDashboardViewModel
        {
            // Veteriner profili ve bağlı kullanıcı hesabı
            // birlikte aktif olmalıdır.
            ActiveVeterinarianCount = await _context.Veterinarians
                .CountAsync(v => v.IsActive && v.User.IsActive),

            ActivePetCount = await _context.Pets
                .CountAsync(p => p.IsActive),

            ActiveServiceCount = await _context.Services
                .CountAsync(s => s.IsActive),

            PendingAppointmentCount = await _context.Appointments
                .CountAsync(a => a.Status == AppointmentStatus.Pending),

            TotalAppointmentCount = report.TotalAppointmentsCount,

            CompletedAppointmentCount =
                report.TotalCompletedAppointmentsCount,

            CompletedServicesFeeTotal =
                report.TotalCompletedServicesFee
        };

        return ServiceResult<AdminDashboardViewModel>.Success(model);
    }
    public async Task<ServiceResult<List<AdminUserViewModel>>>
    GetUsersAsync(ClaimsPrincipal actor)
    {
        var userId = actor.FindFirstValue(ClaimTypes.NameIdentifier);

        if (actor.Identity?.IsAuthenticated != true ||
            string.IsNullOrWhiteSpace(userId))
        {
            return ServiceResult<List<AdminUserViewModel>>.Failure(
                ServiceStatusCode.Unauthorized,
                "Oturum açmanız gerekmektedir.");
        }

        var isActive = await _context.Users
            .AnyAsync(u => u.Id == userId && u.IsActive);

        if (!isActive)
        {
            return ServiceResult<List<AdminUserViewModel>>.Failure(
                ServiceStatusCode.Unauthorized,
                "Kullanıcı hesabınız aktif değildir.");
        }

        if (!actor.IsInRole(AppRoles.Admin))
        {
            return ServiceResult<List<AdminUserViewModel>>.Failure(
                ServiceStatusCode.Forbidden,
                "Bu ekrana yalnızca yöneticiler erişebilir.");
        }

        var users = await _context.Users
            .AsNoTracking()
            .OrderByDescending(u => u.IsActive)
            .ThenBy(u => u.FullName)
            .Select(u => new
            {
                u.Id,
                u.FullName,
                u.Email,
                u.IsActive
            })
            .ToListAsync();

        // Her kullanıcı için ayrı sorgu yapmak yerine
        // kullanıcı ve rol ilişkilerini topluca alıyoruz.
        var userRoles = await (
            from userRole in _context.UserRoles
            join role in _context.Roles
                on userRole.RoleId equals role.Id
            select new
            {
                userRole.UserId,
                RoleName = role.Name ?? string.Empty
            })
            .ToListAsync();

        var rolesByUser = userRoles.ToLookup(
            r => r.UserId,
            r => r.RoleName);

        var model = users.Select(u => new AdminUserViewModel
        {
            FullName = u.FullName,
            Email = u.Email ?? string.Empty,
            IsActive = u.IsActive,

            Roles = rolesByUser[u.Id]
                .OrderBy(r => r)
                .ToList()

        }).ToList();

        return ServiceResult<List<AdminUserViewModel>>
            .Success(model);
    }
}