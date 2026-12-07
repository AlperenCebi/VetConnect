
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Security;
using VetConnect.Web.ViewModels.Veterinarian;

namespace VetConnect.Web.Services;

public class VeterinarianManagementService
{
    private readonly ApplicationDbContext _context;
    private readonly IResourceOwnershipService _ownershipService;

    public VeterinarianManagementService(
        ApplicationDbContext context,
        IResourceOwnershipService ownershipService)
    {
        _context = context;
        _ownershipService = ownershipService;
    }

    // Kullanıcının rolüne göre erişebileceği veterinerler.
    private IQueryable<Veterinarian> GetVisibleVeterinarians(
        ClaimsPrincipal actor)
    {
        var query = _context.Veterinarians.AsNoTracking();

        if (actor.Identity?.IsAuthenticated != true)
        {
            return query.Where(v => false);
        }

        if (actor.IsInRole(AppRoles.Admin))
        {
            return query;
        }

        query = query.Where(v =>
            v.IsActive &&
            v.User.IsActive &&
            v.Clinic.IsActive);

        if (actor.IsInRole(AppRoles.Veterinarian))
        {
            string? userId =
                _ownershipService.GetCurrentUserId(actor);

            return query.Where(v => v.UserId == userId);
        }

        if (actor.IsInRole(AppRoles.Member))
        {
            return query;
        }

        return query.Where(v => false);
    }

    // Yalnızca ekranlarda kullanılacak alanları seçiyoruz.
    private IQueryable<VeterinarianDisplayViewModel>
        GetDisplayQuery(ClaimsPrincipal actor)
    {
        bool canSeeLicense =
            actor.IsInRole(AppRoles.Admin) ||
            actor.IsInRole(AppRoles.Veterinarian);

        return GetVisibleVeterinarians(actor)
            .Select(v => new VeterinarianDisplayViewModel
            {
                Id = v.Id,
                FullName = v.User.FullName,
                LicenseNumber = canSeeLicense
                    ? v.LicenseNumber : null,
                Title = v.Title,
                Biography = v.Biography,
                ClinicName = v.Clinic.Name,
                IsActive = v.IsActive
            });
    }

    // Veterinerleri listeleme.
    public List<VeterinarianDisplayViewModel> GetVeterinarians(
        ClaimsPrincipal actor)
    {
        return GetDisplayQuery(actor)
            .OrderBy(v => v.FullName)
            .ThenBy(v => v.Id)
            .ToList();
    }

    // Veteriner detaylarını görüntüleme.
    public VeterinarianDisplayViewModel? GetVeterinarianById(
        ClaimsPrincipal actor, int id)
    {
        return GetDisplayQuery(actor)
            .SingleOrDefault(v => v.Id == id);
    }

    // Sistemdeki aktif kliniğin ID değerini alma.
    public int? GetActiveClinicId()
    {
        return _context.Clinics
            .Where(c => c.IsActive)
            .Select(c => (int?)c.Id)
            .SingleOrDefault();
    }

    // Veteriner profili olmayan aktif kullanıcıları listeleme.
    public List<SelectListItem> GetLinkCandidates(
        ClaimsPrincipal actor)
    {
        if (actor.Identity?.IsAuthenticated != true ||
            !actor.IsInRole(AppRoles.Admin))
        {
            return new List<SelectListItem>();
        }

        return _context.Users
            .AsNoTracking()
            .Where(u => u.IsActive &&
                        u.VeterinarianProfile == null)
            .OrderBy(u => u.FullName)
            .Select(u => new SelectListItem
            {
                Value = u.Id,
                Text = u.FullName + " (" + u.Email + ")"
            })
            .ToList();
    }

    // Veteriner profil bilgilerini güncelleme.
    public ServiceResult UpdateVeterinarian(
        ClaimsPrincipal actor,
        int id,
        VeterinarianEditViewModel model)
    {
        if (actor.Identity?.IsAuthenticated != true)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Unauthorized,
                "Oturum açmanız gerekiyor.");
        }

        if (!actor.IsInRole(AppRoles.Admin))
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Forbidden,
                "Bu işlem için yönetici yetkisi gerekiyor.");
        }

        var validationResults =
            new List<ValidationResult>();

        bool isValid = Validator.TryValidateObject(
            model,
            new ValidationContext(model),
            validationResults,
            true);

        if (!isValid)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.ValidationError,
                "Veteriner bilgilerini kontrol ediniz.",
                validationResults.Select(v =>
                    v.ErrorMessage ?? "Geçersiz değer."));
        }

        var veterinarian = _context.Veterinarians
            .Include(v => v.User)
            .SingleOrDefault(v => v.Id == id);

        if (veterinarian == null)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.NotFound,
                "Veteriner kaydı bulunamadı.");
        }

        string licenseNumber = model.LicenseNumber.Trim();

        bool licenseExists = _context.Veterinarians.Any(v =>
            v.Id != id &&
            v.LicenseNumber == licenseNumber);

        if (licenseExists)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Conflict,
                "Bu ruhsat numarası zaten kullanılmaktadır.");
        }

        veterinarian.User.FullName =
            model.FullName.Trim();

        veterinarian.LicenseNumber = licenseNumber;

        veterinarian.Title =
            string.IsNullOrWhiteSpace(model.Title)
                ? null : model.Title.Trim();

        veterinarian.Biography =
            string.IsNullOrWhiteSpace(model.Biography)
                ? null : model.Biography.Trim();

        _context.SaveChanges();

        return ServiceResult.Success();
    }
}
