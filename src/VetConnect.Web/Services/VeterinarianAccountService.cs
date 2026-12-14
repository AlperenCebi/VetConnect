using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Security;

namespace VetConnect.Web.Services;

// Veteriner hesap yaşam döngüsünü tek merkezde ve yalnızca Admin rolüne özel olarak yönetir.
// Yetki kontrolünü servis katmanında da zorunlu kılarak Controller/API/MCP katmanında
// gözden kaçabilecek yetki yükseltme (privilege escalation) risklerini ortadan kaldırır.
public sealed class VeterinarianAccountService : IVeterinarianAccountService
{
    private readonly ApplicationDbContext _dbContext;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;

    public VeterinarianAccountService(
        ApplicationDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager)
    {
        _dbContext = dbContext;
        _userManager = userManager;
        _roleManager = roleManager;
    }

    public async Task<ServiceResult<Veterinarian>> CreateVeterinarianAccountAsync(
        ClaimsPrincipal actor,
        CreateVeterinarianAccountRequest request,
        CancellationToken cancellationToken = default)
    {
        var authError = EnsureAdminActor<Veterinarian>(actor);
        if (authError is not null)
        {
            return authError;
        }

        var email = request.Email?.Trim();
        var fullName = request.FullName?.Trim();
        var licenseNumber = request.LicenseNumber?.Trim();

        if (string.IsNullOrWhiteSpace(email) ||
            string.IsNullOrWhiteSpace(fullName) ||
            string.IsNullOrWhiteSpace(request.Password) ||
            string.IsNullOrWhiteSpace(licenseNumber))
        {
            return ServiceResult<Veterinarian>.Failure(
                ServiceStatusCode.ValidationError,
                "Ad soyad, e-posta, parola ve ruhsat numarası alanları zorunludur.");
        }

        var clinicExists = await _dbContext.Clinics
            .AnyAsync(c => c.Id == request.ClinicId && c.IsActive, cancellationToken);
        if (!clinicExists)
        {
            return ServiceResult<Veterinarian>.Failure(
                ServiceStatusCode.NotFound,
                "Seçilen aktif klinik bulunamadı.");
        }

        var licenseExists = await _dbContext.Veterinarians
            .AnyAsync(v => v.LicenseNumber == licenseNumber, cancellationToken);
        if (licenseExists)
        {
            return ServiceResult<Veterinarian>.Failure(
                ServiceStatusCode.Conflict,
                "Bu ruhsat numarası başka bir veteriner hekime zaten tanımlı.");
        }

        // Kullanıcı oluşturma, Veteriner rolü atama ve Veterinarian kaydını tek bir
        // veritabanı işleminde (transaction) yürütüyoruz. Herhangi bir adımda hata oluşursa
        // rolü atanmış ancak profili eksik yetim kullanıcı oluşması engellenir.
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        await EnsureVeterinarianRoleExistsAsync();

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = fullName,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        var createUserResult = await _userManager.CreateAsync(user, request.Password);
        if (!createUserResult.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ServiceResult<Veterinarian>.Failure(
                ServiceStatusCode.ValidationError,
                "Veteriner kullanıcı hesabı oluşturulamadı.",
                createUserResult.Errors.Select(e => e.Description));
        }

        var addRoleResult = await _userManager.AddToRoleAsync(user, AppRoles.Veterinarian);
        if (!addRoleResult.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ServiceResult<Veterinarian>.Failure(
                ServiceStatusCode.ValidationError,
                "Kullanıcıya Veteriner rolü atanamadı.",
                addRoleResult.Errors.Select(e => e.Description));
        }

        var veterinarian = new Veterinarian
        {
            UserId = user.Id,
            ClinicId = request.ClinicId,
            LicenseNumber = licenseNumber,
            Title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim(),
            Biography = string.IsNullOrWhiteSpace(request.Biography) ? null : request.Biography.Trim(),
            IsActive = true
        };

        _dbContext.Veterinarians.Add(veterinarian);
        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return ServiceResult<Veterinarian>.Success(veterinarian);
    }

    public async Task<ServiceResult<Veterinarian>> LinkExistingUserAsVeterinarianAsync(
        ClaimsPrincipal actor,
        LinkVeterinarianAccountRequest request,
        CancellationToken cancellationToken = default)
    {
        var authError = EnsureAdminActor<Veterinarian>(actor);
        if (authError is not null)
        {
            return authError;
        }

        var userId = request.UserId?.Trim();
        var licenseNumber = request.LicenseNumber?.Trim();

        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(licenseNumber))
        {
            return ServiceResult<Veterinarian>.Failure(
                ServiceStatusCode.ValidationError,
                "Kullanıcı kimliği ve ruhsat numarası zorunludur.");
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null || !user.IsActive)
        {
            return ServiceResult<Veterinarian>.Failure(
                ServiceStatusCode.NotFound,
                "İlişkilendirilecek aktif kullanıcı bulunamadı.");
        }

        var clinicExists = await _dbContext.Clinics
            .AnyAsync(c => c.Id == request.ClinicId && c.IsActive, cancellationToken);
        if (!clinicExists)
        {
            return ServiceResult<Veterinarian>.Failure(
                ServiceStatusCode.NotFound,
                "Seçilen aktif klinik bulunamadı.");
        }

        var alreadyLinked = await _dbContext.Veterinarians
            .AnyAsync(v => v.UserId == user.Id, cancellationToken);
        if (alreadyLinked)
        {
            return ServiceResult<Veterinarian>.Failure(
                ServiceStatusCode.Conflict,
                "Bu kullanıcı zaten bir veteriner profiliyle ilişkilendirilmiş.");
        }

        var licenseExists = await _dbContext.Veterinarians
            .AnyAsync(v => v.LicenseNumber == licenseNumber, cancellationToken);
        if (licenseExists)
        {
            return ServiceResult<Veterinarian>.Failure(
                ServiceStatusCode.Conflict,
                "Bu ruhsat numarası başka bir veteriner hekime zaten tanımlı.");
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        await EnsureVeterinarianRoleExistsAsync();

        if (!await _userManager.IsInRoleAsync(user, AppRoles.Veterinarian))
        {
            var addRoleResult = await _userManager.AddToRoleAsync(user, AppRoles.Veterinarian);
            if (!addRoleResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ServiceResult<Veterinarian>.Failure(
                    ServiceStatusCode.ValidationError,
                    "Kullanıcıya Veteriner rolü atanamadı.",
                    addRoleResult.Errors.Select(e => e.Description));
            }
        }

        var veterinarian = new Veterinarian
        {
            UserId = user.Id,
            ClinicId = request.ClinicId,
            LicenseNumber = licenseNumber,
            Title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim(),
            Biography = string.IsNullOrWhiteSpace(request.Biography) ? null : request.Biography.Trim(),
            IsActive = true
        };

        _dbContext.Veterinarians.Add(veterinarian);
        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return ServiceResult<Veterinarian>.Success(veterinarian);
    }

    public async Task<ServiceResult> DeactivateVeterinarianAccountAsync(
        ClaimsPrincipal actor,
        int veterinarianId,
        CancellationToken cancellationToken = default)
    {
        var authError = EnsureAdminActor(actor);
        if (authError is not null)
        {
            return authError;
        }

        // Geçmiş randevu ve aşı kayıtlarını korumak için veteriner kaydını fiziksel olarak
        // silmek yerine pasifleştiriyoruz ve aktif Veteriner rolünü kullanıcıdan kaldırıyoruz.
        // Okuma ve yazmayı tek BEGIN IMMEDIATE işlemi içinde tutarak eş zamanlı randevu
        // oluşturma ile oluşabilecek SQLite kilit çakışmalarını güvenle yönetiyoruz.
        return await SqliteWriteTransactionHelper.ExecuteAsync(
            _dbContext,
            async ct =>
            {
                var veterinarian = await _dbContext.Veterinarians
                    .Include(v => v.User)
                    .SingleOrDefaultAsync(v => v.Id == veterinarianId, ct);

                if (veterinarian is null)
                {
                    return ServiceResult.Failure(
                        ServiceStatusCode.NotFound,
                        "Veteriner kaydı bulunamadı.");
                }

                veterinarian.IsActive = false;
                await _dbContext.SaveChangesAsync(ct);

                if (await _userManager.IsInRoleAsync(veterinarian.User, AppRoles.Veterinarian))
                {
                    var removeRoleResult = await _userManager.RemoveFromRoleAsync(veterinarian.User, AppRoles.Veterinarian);
                    if (!removeRoleResult.Succeeded)
                    {
                        return ServiceResult.Failure(
                            ServiceStatusCode.ValidationError,
                            "Veteriner rolü kullanıcıdan kaldırılamadı.",
                            removeRoleResult.Errors.Select(e => e.Description));
                    }
                }

                return ServiceResult.Success();
            },
            cancellationToken);
    }

    private async Task EnsureVeterinarianRoleExistsAsync()
    {
        if (!await _roleManager.RoleExistsAsync(AppRoles.Veterinarian))
        {
            await _roleManager.CreateAsync(new IdentityRole(AppRoles.Veterinarian));
        }
    }

    private static ServiceResult<T>? EnsureAdminActor<T>(ClaimsPrincipal? actor)
    {
        if (actor?.Identity?.IsAuthenticated != true)
        {
            return ServiceResult<T>.Failure(
                ServiceStatusCode.Unauthorized,
                "Bu işlem için oturum açmanız gerekir.");
        }

        if (!actor.IsInRole(AppRoles.Admin))
        {
            return ServiceResult<T>.Failure(
                ServiceStatusCode.Forbidden,
                "Veteriner hesabı yönetim işlemleri yalnızca Yönetici (Admin) rolü tarafından yapılabilir.");
        }

        return null;
    }

    private static ServiceResult? EnsureAdminActor(ClaimsPrincipal? actor)
    {
        if (actor?.Identity?.IsAuthenticated != true)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Unauthorized,
                "Bu işlem için oturum açmanız gerekir.");
        }

        if (!actor.IsInRole(AppRoles.Admin))
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Forbidden,
                "Veteriner hesabı yönetim işlemleri yalnızca Yönetici (Admin) rolü tarafından yapılabilir.");
        }

        return null;
    }
}
