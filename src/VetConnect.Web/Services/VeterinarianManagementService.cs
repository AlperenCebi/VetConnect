
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Security;
using VetConnect.Web.ViewModels.Veterinarian;
using VetConnect.Web.Models.Enums;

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
        var model = GetDisplayQuery(actor)
            .SingleOrDefault(v => v.Id == id);

        if (model == null)
        {
            return null;
        }

        model.SpecialtyNames = _context.VeterinarianSpecialties
            .Where(vs => vs.VeterinarianId == id)
            .OrderBy(vs => vs.Specialty.Name)
            .Select(vs => vs.Specialty.Name)
            .ToList();

        bool isAdmin = actor.IsInRole(AppRoles.Admin);

        model.ServiceNames = _context.VeterinarianServices
            .Where(vs => vs.VeterinarianId == id &&
                (isAdmin || vs.Service.IsActive))
            .OrderBy(vs => vs.Service.Name)
            .Select(vs => vs.Service.IsActive
                ? vs.Service.Name
                : vs.Service.Name + " (Pasif)")
            .ToList();

        return model;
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

    // Veterinerin uzmanlık atama ekranını hazırlama.
    public VeterinarianAssignmentViewModel? GetSpecialtyAssignments(
        ClaimsPrincipal actor, int id)
    {
        if (actor.Identity?.IsAuthenticated != true ||
            !actor.IsInRole(AppRoles.Admin))
        {
            return null;
        }

        var veterinarian = _context.Veterinarians
            .AsNoTracking()
            .Include(v => v.User)
            .SingleOrDefault(v => v.Id == id);

        if (veterinarian == null)
        {
            return null;
        }

        var selectedIds = _context.VeterinarianSpecialties
            .Where(vs => vs.VeterinarianId == id)
            .Select(vs => vs.SpecialtyId)
            .ToList();

        var specialties = _context.Specialties
            .AsNoTracking()
            .OrderBy(s => s.Name)
            .ToList();

        VeterinarianAssignmentViewModel model =
            new VeterinarianAssignmentViewModel();

        model.VeterinarianId = veterinarian.Id;
        model.VeterinarianName = veterinarian.User.FullName;
        model.SelectedIds = selectedIds;

        foreach (var specialty in specialties)
        {
            model.Options.Add(new SelectListItem
            {
                Value = specialty.Id.ToString(),
                Text = specialty.Name,
                Selected = selectedIds.Contains(specialty.Id)
            });
        }

        return model;
    }

    // Veterinerin uzmanlık ilişkilerini güncelleme.
    public ServiceResult UpdateSpecialtyAssignments(
        ClaimsPrincipal actor,
        int id,
        List<int> selectedIds)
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

        var distinctIds = selectedIds.Distinct().ToList();

        return SqliteWriteTransactionHelper.Execute(_context, () =>
        {
            var veterinarian = _context.Veterinarians
                .SingleOrDefault(v => v.Id == id);

            if (veterinarian == null)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.NotFound,
                    "Veteriner bulunamadı.");
            }

            var validIds = _context.Specialties
                .Where(s => distinctIds.Contains(s.Id))
                .Select(s => s.Id)
                .ToList();

            if (validIds.Count != distinctIds.Count)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.ValidationError,
                    "Geçersiz uzmanlık alanı seçildi.");
            }

            var existingRelations = _context.VeterinarianSpecialties
                .Where(vs => vs.VeterinarianId == id)
                .ToList();

            // Seçimi kaldırılan uzmanlıkları sil.
            foreach (var relation in existingRelations)
            {
                if (!distinctIds.Contains(relation.SpecialtyId))
                {
                    _context.VeterinarianSpecialties.Remove(relation);
                }
            }

            // Yeni seçilen uzmanlıkları ekle.
            foreach (int specialtyId in distinctIds)
            {
                bool alreadyExists = existingRelations.Any(
                    vs => vs.SpecialtyId == specialtyId);

                if (!alreadyExists)
                {
                    VeterinarianSpecialty relation =
                        new VeterinarianSpecialty
                        {
                            VeterinarianId = id,
                            SpecialtyId = specialtyId
                        };

                    _context.VeterinarianSpecialties.Add(relation);
                }
            }

            _context.SaveChanges();

            return ServiceResult.Success();
        });
    }

    // Veterinerin hizmet atama ekranını hazırlama.
    public VeterinarianAssignmentViewModel? GetServiceAssignments(
        ClaimsPrincipal actor, int id)
    {
        if (actor.Identity?.IsAuthenticated != true ||
            !actor.IsInRole(AppRoles.Admin))
        {
            return null;
        }

        var veterinarian = _context.Veterinarians
            .AsNoTracking()
            .Include(v => v.User)
            .SingleOrDefault(v => v.Id == id);

        if (veterinarian == null)
        {
            return null;
        }

        var selectedIds = _context.VeterinarianServices
            .Where(vs => vs.VeterinarianId == id)
            .Select(vs => vs.ServiceId)
            .ToList();

        var services = _context.Services
            .AsNoTracking()
            .Where(s => s.ClinicId == veterinarian.ClinicId &&
                (s.IsActive || selectedIds.Contains(s.Id)))
            .OrderBy(s => s.Name)
            .ToList();

        VeterinarianAssignmentViewModel model =
            new VeterinarianAssignmentViewModel();

        model.VeterinarianId = veterinarian.Id;
        model.VeterinarianName = veterinarian.User.FullName;
        model.SelectedIds = selectedIds;

        foreach (var service in services)
        {
            string serviceName = service.Name;

            if (!service.IsActive)
            {
                serviceName += " (Pasif)";
            }

            model.Options.Add(new SelectListItem
            {
                Value = service.Id.ToString(),
                Text = serviceName,
                Selected = selectedIds.Contains(service.Id)
            });
        }

        return model;
    }

    // Veterinerin hizmet ilişkilerini güncelleme.
    public ServiceResult UpdateServiceAssignments(
        ClaimsPrincipal actor,
        int id,
        List<int> selectedIds)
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

        var distinctIds = selectedIds.Distinct().ToList();

        return SqliteWriteTransactionHelper.Execute(_context, () =>
        {
            var veterinarian = _context.Veterinarians
                .SingleOrDefault(v => v.Id == id);

            if (veterinarian == null)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.NotFound,
                    "Veteriner bulunamadı.");
            }

            var existingRelations = _context.VeterinarianServices
                .Where(vs => vs.VeterinarianId == id)
                .ToList();

            var existingIds = existingRelations
                .Select(vs => vs.ServiceId)
                .ToList();

            // Seçilen hizmetlerin geçerliliğini kontrol et.
            var validIds = _context.Services
                .Where(s =>
                    s.ClinicId == veterinarian.ClinicId &&
                    distinctIds.Contains(s.Id) &&
                    (s.IsActive || existingIds.Contains(s.Id)))
                .Select(s => s.Id)
                .ToList();

            if (validIds.Count != distinctIds.Count)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.ValidationError,
                    "Geçersiz veya pasif hizmet seçildi.");
            }

            // Kaldırılmak istenen hizmetleri belirle.
            var removedIds = existingIds
                .Where(serviceId => !distinctIds.Contains(serviceId))
                .ToList();

            DateTime now = DateTime.UtcNow;

            // Aktif randevuların etkilenmesini önle.
            bool hasAppointments = _context.Appointments.Any(a =>
                a.VeterinarianId == id &&
                removedIds.Contains(a.ServiceId) &&
                a.EndTimeUtc > now &&
                (a.Status == AppointmentStatus.Pending ||
                 a.Status == AppointmentStatus.Approved));

            if (hasAppointments)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.Conflict,
                    "Bekleyen veya onaylanmış randevusu bulunan hizmetler kaldırılamaz.");
            }

            // Seçimi kaldırılan hizmet ilişkilerini sil.
            foreach (var relation in existingRelations)
            {
                if (!distinctIds.Contains(relation.ServiceId))
                {
                    _context.VeterinarianServices.Remove(relation);
                }
            }

            // Yeni seçilen hizmetleri veterinere ata.
            foreach (int serviceId in distinctIds)
            {
                bool alreadyExists = existingRelations.Any(
                    vs => vs.ServiceId == serviceId);

                if (!alreadyExists)
                {
                    VeterinarianService relation =
                        new VeterinarianService
                        {
                            VeterinarianId = id,
                            ServiceId = serviceId
                        };

                    _context.VeterinarianServices.Add(relation);
                }
            }

            _context.SaveChanges();

            return ServiceResult.Success();
        });
    }

}
