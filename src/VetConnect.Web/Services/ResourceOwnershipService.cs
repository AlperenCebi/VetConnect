using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Security;

namespace VetConnect.Web.Services;

// Tüm sistem modüllerinde kaynak bazlı erişim ve sahiplik kurallarını tek merkezden uygular.
// Böylece MVC ekranları, REST API uç noktaları ve MCP araçları aynı IDOR koruma
// sınırlarını tekrar kod yazmadan garanti altına alır.
public sealed class ResourceOwnershipService : IResourceOwnershipService
{
    private readonly ApplicationDbContext _dbContext;

    public ResourceOwnershipService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public string? GetCurrentUserId(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        return user.FindFirstValue(ClaimTypes.NameIdentifier);
    }

    public async Task<int?> GetCurrentVeterinarianIdAsync(
        ClaimsPrincipal? user,
        CancellationToken cancellationToken = default)
    {
        var userId = GetCurrentUserId(user);
        if (userId is null || !user!.IsInRole(AppRoles.Veterinarian))
        {
            return null;
        }

        // Sadece aktif veteriner profili olan kullanıcılar hekim yetkilerini kullanabilir.
        return await _dbContext.Veterinarians
            .AsNoTracking()
            .Where(v => v.UserId == userId && v.IsActive)
            .Select(v => (int?)v.Id)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<bool> CanViewPetAsync(
        ClaimsPrincipal? user,
        int petId,
        CancellationToken cancellationToken = default)
    {
        var userId = GetCurrentUserId(user);
        if (userId is null)
        {
            return false;
        }

        var petOwnerId = await _dbContext.Pets
            .AsNoTracking()
            .Where(p => p.Id == petId)
            .Select(p => p.OwnerId)
            .SingleOrDefaultAsync(cancellationToken);

        if (petOwnerId is null)
        {
            return false;
        }

        if (user!.IsInRole(AppRoles.Admin) || petOwnerId == userId)
        {
            return true;
        }

        // Veteriner hekim yalnızca kendi randevu veya aşı ilişkisi bulunan hastaların
        // profil detayına okuyucu olarak erişebilir; ilgisiz üye hayvanlarını göremez.
        var vetId = await GetCurrentVeterinarianIdAsync(user, cancellationToken);
        if (vetId is null)
        {
            return false;
        }

        var hasAppointment = await _dbContext.Appointments
            .AsNoTracking()
            .AnyAsync(a => a.PetId == petId && a.VeterinarianId == vetId.Value, cancellationToken);

        if (hasAppointment)
        {
            return true;
        }

        return await _dbContext.VaccinationRecords
            .AsNoTracking()
            .AnyAsync(v => v.PetId == petId && v.VeterinarianId == vetId.Value, cancellationToken);
    }

    public async Task<bool> CanManagePetAsync(
        ClaimsPrincipal? user,
        int petId,
        CancellationToken cancellationToken = default)
    {
        var userId = GetCurrentUserId(user);
        if (userId is null)
        {
            return false;
        }

        var petOwnerId = await _dbContext.Pets
            .AsNoTracking()
            .Where(p => p.Id == petId)
            .Select(p => p.OwnerId)
            .SingleOrDefaultAsync(cancellationToken);

        if (petOwnerId is null)
        {
            return false;
        }

        // Hayvanın giriş yapan kullanıcıya ait olup olmadığını kontrol ediyoruz.
        // Bu kontrol sayesinde kullanıcı, URL'deki ID değerini değiştirerek
        // başka bir hayvan sahibinin kayıtlarını düzenleyemez veya silemez.
        return user!.IsInRole(AppRoles.Admin) || petOwnerId == userId;
    }

    public async Task<bool> CanViewVaccinationRecordsAsync(
        ClaimsPrincipal? user,
        int petId,
        CancellationToken cancellationToken = default)
    {
        var userId = GetCurrentUserId(user);
        if (userId is null)
        {
            return false;
        }

        var petOwnerId = await _dbContext.Pets
            .AsNoTracking()
            .Where(p => p.Id == petId)
            .Select(p => p.OwnerId)
            .SingleOrDefaultAsync(cancellationToken);

        if (petOwnerId is null)
        {
            return false;
        }

        if (user!.IsInRole(AppRoles.Admin) || petOwnerId == userId)
        {
            return true;
        }

        var vetId = await GetCurrentVeterinarianIdAsync(user, cancellationToken);
        return vetId is not null;
    }

    public async Task<bool> CanRecordVaccinationAsync(
        ClaimsPrincipal? user,
        int petId,
        CancellationToken cancellationToken = default)
    {
        var userId = GetCurrentUserId(user);
        if (userId is null)
        {
            return false;
        }

        var petExists = await _dbContext.Pets
            .AsNoTracking()
            .AnyAsync(p => p.Id == petId && p.IsActive, cancellationToken);

        if (!petExists)
        {
            return false;
        }

        if (user!.IsInRole(AppRoles.Admin))
        {
            return true;
        }

        var vetId = await GetCurrentVeterinarianIdAsync(user, cancellationToken);
        return vetId is not null;
    }

    public async Task<bool> CanBookAppointmentForPetAsync(
        ClaimsPrincipal? user,
        int petId,
        CancellationToken cancellationToken = default)
    {
        var userId = GetCurrentUserId(user);
        if (userId is null)
        {
            return false;
        }

        var petOwnerId = await _dbContext.Pets
            .AsNoTracking()
            .Where(p => p.Id == petId && p.IsActive)
            .Select(p => p.OwnerId)
            .SingleOrDefaultAsync(cancellationToken);

        if (petOwnerId is null)
        {
            return false;
        }

        return user!.IsInRole(AppRoles.Admin) || petOwnerId == userId;
    }

    public async Task<bool> CanViewAppointmentAsync(
        ClaimsPrincipal? user,
        int appointmentId,
        CancellationToken cancellationToken = default)
    {
        var userId = GetCurrentUserId(user);
        if (userId is null)
        {
            return false;
        }

        var appointment = await _dbContext.Appointments
            .AsNoTracking()
            .Where(a => a.Id == appointmentId)
            .Select(a => new
            {
                OwnerId = a.Pet.OwnerId,
                a.VeterinarianId
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (appointment is null)
        {
            return false;
        }

        if (user!.IsInRole(AppRoles.Admin) || appointment.OwnerId == userId)
        {
            return true;
        }

        var vetId = await GetCurrentVeterinarianIdAsync(user, cancellationToken);
        return vetId.HasValue && vetId.Value == appointment.VeterinarianId;
    }

    public async Task<bool> CanDecideAppointmentAsync(
        ClaimsPrincipal? user,
        int appointmentId,
        CancellationToken cancellationToken = default)
    {
        var userId = GetCurrentUserId(user);
        if (userId is null)
        {
            return false;
        }

        var assignedVetId = await _dbContext.Appointments
            .AsNoTracking()
            .Where(a => a.Id == appointmentId)
            .Select(a => (int?)a.VeterinarianId)
            .SingleOrDefaultAsync(cancellationToken);

        if (!assignedVetId.HasValue)
        {
            return false;
        }

        if (user!.IsInRole(AppRoles.Admin))
        {
            return true;
        }

        // Randevuyu onaylama veya reddetme yetkisi yalnızca Admin'e veya
        // o randevuya atanmış aktif veterinere aittir; başka bir veteriner işlem yapamaz.
        var vetId = await GetCurrentVeterinarianIdAsync(user, cancellationToken);
        return vetId.HasValue && vetId.Value == assignedVetId.Value;
    }

    public Task<bool> CanCancelAppointmentAsync(
        ClaimsPrincipal? user,
        int appointmentId,
        CancellationToken cancellationToken = default)
    {
        // Admin, hayvan sahibi veya randevuya atanmış veteriner iptal işlemi yapabilir.
        return CanViewAppointmentAsync(user, appointmentId, cancellationToken);
    }

    public async Task<bool> CanEditExaminationNotesAsync(
        ClaimsPrincipal? user,
        int appointmentId,
        CancellationToken cancellationToken = default)
    {
        // Tıbbi kayıt bütünlüğü gereği muayene notu, tanı ve tedavi planı alanları
        // yalnızca ilgili randevuya atanmış aktif veteriner hekim tarafından girilebilir.
        var vetId = await GetCurrentVeterinarianIdAsync(user, cancellationToken);
        if (!vetId.HasValue)
        {
            return false;
        }

        return await _dbContext.Appointments
            .AsNoTracking()
            .AnyAsync(a => a.Id == appointmentId && a.VeterinarianId == vetId.Value, cancellationToken);
    }

    public async Task<bool> CanManageVeterinarianAvailabilityAsync(
        ClaimsPrincipal? user,
        int veterinarianId,
        CancellationToken cancellationToken = default)
    {
        var userId = GetCurrentUserId(user);
        if (userId is null)
        {
            return false;
        }

        var vetExists = await _dbContext.Veterinarians
            .AsNoTracking()
            .AnyAsync(v => v.Id == veterinarianId, cancellationToken);

        if (!vetExists)
        {
            return false;
        }

        if (user!.IsInRole(AppRoles.Admin))
        {
            return true;
        }

        // Bir veteriner yalnızca kendi müsaitlik takvimini yönetebilir;
        // başka bir veterinerin çalışma dilimlerine müdahale edemez.
        var vetId = await GetCurrentVeterinarianIdAsync(user, cancellationToken);
        return vetId.HasValue && vetId.Value == veterinarianId;
    }
}
