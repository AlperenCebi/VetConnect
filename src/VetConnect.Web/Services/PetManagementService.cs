
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Security;
using VetConnect.Web.ViewModels.Pet;

namespace VetConnect.Web.Services;

public class PetManagementService
{
    private readonly ApplicationDbContext _context;
    private readonly IResourceOwnershipService _ownershipService;
    private readonly UserManager<ApplicationUser> _userManager;

    public PetManagementService(
        ApplicationDbContext context,
        IResourceOwnershipService ownershipService,
        UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _ownershipService = ownershipService;
        _userManager = userManager;
    }

    // Hayvan yönetimine izin verilen rolleri kontrol et.
    private bool CanManagePets(ClaimsPrincipal actor)
    {
        return actor.Identity?.IsAuthenticated == true &&
            (actor.IsInRole(AppRoles.Admin) ||
             actor.IsInRole(AppRoles.Member));
    }

    // Kullanıcının görüntüleyebileceği hayvanları belirle.
    private async Task<IQueryable<Pet>> GetVisiblePetsAsync(
        ClaimsPrincipal actor)
    {
        var query = _context.Pets.AsNoTracking();

        string? userId =
            _ownershipService.GetCurrentUserId(actor);

        if (userId == null)
        {
            return query.Where(p => false);
        }

        if (actor.IsInRole(AppRoles.Admin))
        {
            return query;
        }

        int? veterinarianId = await _ownershipService
            .GetCurrentVeterinarianIdAsync(actor);

        bool isMember = actor.IsInRole(AppRoles.Member);

        if (veterinarianId.HasValue)
        {
            return query.Where(p =>
                (isMember && p.OwnerId == userId) ||
                p.Appointments.Any(a =>
                    a.VeterinarianId == veterinarianId.Value) ||
                p.VaccinationRecords.Any(v =>
                    v.VeterinarianId == veterinarianId.Value));
        }

        if (isMember)
        {
            return query.Where(p => p.OwnerId == userId);
        }

        return query.Where(p => false);
    }

    // Entity bilgilerini görüntüleme modeline dönüştür.
    private IQueryable<PetDisplayViewModel> GetDisplayQuery(
        IQueryable<Pet> query,
        ClaimsPrincipal actor)
    {
        bool isAdmin = actor.IsInRole(AppRoles.Admin);
        bool isMember = actor.IsInRole(AppRoles.Member);

        string? userId =
            _ownershipService.GetCurrentUserId(actor);

        return query.Select(p => new PetDisplayViewModel
        {
            Id = p.Id,
            Name = p.Name,
            Species = p.Species,
            Breed = p.Breed,
            Gender = p.Gender,
            BirthDate = p.BirthDate,
            WeightKg = p.WeightKg,
            MicrochipNumber = p.MicrochipNumber,
            Notes = p.Notes,
            OwnerName = p.Owner.FullName,
            IsActive = p.IsActive,
            CanManage = isAdmin ||
                (isMember && p.OwnerId == userId)
        });
    }

    // Evcil hayvanları listele.
    public async Task<List<PetDisplayViewModel>> GetPetsAsync(
        ClaimsPrincipal actor)
    {
        var query = await GetVisiblePetsAsync(actor);

        return await GetDisplayQuery(query, actor)
            .OrderByDescending(p => p.IsActive)
            .ThenBy(p => p.Name)
            .ThenBy(p => p.Id)
            .ToListAsync();
    }

    // Evcil hayvanın detay bilgilerini getir.
    public async Task<PetDisplayViewModel?> GetPetByIdAsync(
        ClaimsPrincipal actor, int id)
    {
        bool canView = await _ownershipService
            .CanViewPetAsync(actor, id);

        if (!canView)
        {
            return null;
        }

        var query = await GetVisiblePetsAsync(actor);

        var model = await GetDisplayQuery(query, actor)
            .SingleOrDefaultAsync(p => p.Id == id);

        if (model == null)
        {
            return null;
        }

        model.CanManage = CanManagePets(actor) &&
            await _ownershipService.CanManagePetAsync(
                actor, id);

        return model;
    }

    // Düzenleme ekranı için mevcut hayvan bilgilerini getir.
    public async Task<PetFormViewModel?> GetEditModelAsync(
        ClaimsPrincipal actor, int id)
    {
        if (!CanManagePets(actor))
        {
            return null;
        }

        bool canManage = await _ownershipService
            .CanManagePetAsync(actor, id);

        if (!canManage)
        {
            return null;
        }

        return await _context.Pets
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new PetFormViewModel
            {
                Id = p.Id,
                Name = p.Name,
                Species = p.Species,
                Breed = p.Breed,
                Gender = p.Gender,
                BirthDate = p.BirthDate,
                WeightKg = p.WeightKg,
                MicrochipNumber = p.MicrochipNumber,
                Notes = p.Notes
            })
            .SingleOrDefaultAsync();
    }

    // Yeni evcil hayvan ekleme ekranını hazırla.
    public async Task<PetCreateViewModel?> GetCreateModelAsync(
        ClaimsPrincipal actor)
    {
        if (!CanManagePets(actor))
        {
            return null;
        }

        string? userId =
            _ownershipService.GetCurrentUserId(actor);

        if (userId == null)
        {
            return null;
        }

        bool isAdmin = actor.IsInRole(AppRoles.Admin);

        var model = new PetCreateViewModel
        {
            IsAdmin = isAdmin
        };

        if (isAdmin)
        {
            // Yalnızca Member rolündeki kullanıcıları getir.
            var members = await _userManager
                .GetUsersInRoleAsync(AppRoles.Member);

            model.Owners = members
                .Where(u => u.IsActive)
                .OrderBy(u => u.FullName)
                .Select(u => new SelectListItem
                {
                    Value = u.Id,
                    Text = u.FullName + " (" + u.Email + ")"
                })
                .ToList();
        }
        else
        {
            model.OwnerId = userId;
        }

        return model;
    }

    // Evcil hayvan bilgileri için ortak doğrulama.
    private async Task<ServiceResult> ValidatePetAsync(
        PetFormViewModel model,
        int? excludePetId = null)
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
                "Evcil hayvan bilgilerini kontrol ediniz.",
                validationResults.Select(v =>
                    v.ErrorMessage ?? "Geçersiz değer."));
        }

        // Kliniğin yerel tarihini belirle.
        var clinicTimeZoneId = await _context.Clinics
            .AsNoTracking()
            .Select(c => c.TimeZoneId)
            .FirstOrDefaultAsync();

        var timeZone = AppointmentService.ResolveClinicTimeZone(
            clinicTimeZoneId ?? "Europe/Istanbul");

        var today = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.UtcNow, timeZone));

        // Gelecekteki doğum tarihlerini engelle.
        if (model.BirthDate.HasValue &&
            model.BirthDate.Value > today)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.ValidationError,
                "Doğum tarihi gelecekte olamaz.");
        }

        // Ağırlık en fazla iki ondalık basamak içermeli.
        if (model.WeightKg.HasValue &&
            decimal.Round(model.WeightKg.Value, 2) !=
            model.WeightKg.Value)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.ValidationError,
                "Ağırlık en fazla iki ondalık basamak içerebilir.");
        }

        // Mikroçip numarası benzersiz olmalı.
        if (!string.IsNullOrWhiteSpace(model.MicrochipNumber))
        {
            string microchipNumber =
                model.MicrochipNumber.Trim();

            bool microchipExists = await _context.Pets.AnyAsync(
                p => p.MicrochipNumber == microchipNumber &&
                     p.Id != excludePetId);

            if (microchipExists)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.Conflict,
                    "Bu mikroçip numarası zaten kullanılmaktadır.");
            }
        }

        return ServiceResult.Success();
    }

    // Yeni evcil hayvan kaydı oluştur.
    public async Task<ServiceResult> CreatePetAsync(
        ClaimsPrincipal actor,
        PetCreateViewModel model)
    {
        if (actor.Identity?.IsAuthenticated != true)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Unauthorized,
                "Oturum açmanız gerekiyor.");
        }

        if (!CanManagePets(actor))
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Forbidden,
                "Evcil hayvan ekleme yetkiniz bulunmamaktadır.");
        }

        string? userId =
            _ownershipService.GetCurrentUserId(actor);

        if (userId == null)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Unauthorized,
                "Kullanıcı bilgisi bulunamadı.");
        }

        // SQLite yazma kilit çakışmalarını ve eş zamanlı mikroçip yarış koşullarını önlemek için
        // doğrulama ve kayıt adımlarını BEGIN IMMEDIATE altında atomik yürütüyoruz.
        return await SqliteWriteTransactionHelper.ExecuteAsync(_context, async _ =>
        {
            string? ownerId;

            if (actor.IsInRole(AppRoles.Admin))
            {
                ownerId = model.OwnerId;
            }
            else
            {
                // Member tarafından gönderilen OwnerId'ye güvenme.
                ownerId = userId;
            }

            if (string.IsNullOrWhiteSpace(ownerId))
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.ValidationError,
                    "Hayvan sahibi seçilmelidir.");
            }

            // Hayvan sahibinin aktif bir üye olduğunu doğrula.
            var owner = await _userManager.FindByIdAsync(ownerId);

            if (owner == null ||
                !owner.IsActive ||
                !await _userManager.IsInRoleAsync(
                    owner, AppRoles.Member))
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.ValidationError,
                    "Geçerli ve aktif bir üye hesabı seçilmelidir.");
            }

            var validationResult = await ValidatePetAsync(model);

            if (!validationResult.Succeeded)
            {
                return validationResult;
            }

            Pet pet = new Pet
            {
                OwnerId = owner.Id,
                Name = model.Name.Trim(),
                Species = model.Species.Trim(),

                Breed = string.IsNullOrWhiteSpace(model.Breed)
                    ? null : model.Breed.Trim(),

                Gender = string.IsNullOrWhiteSpace(model.Gender)
                    ? null : model.Gender.Trim(),

                BirthDate = model.BirthDate,
                WeightKg = model.WeightKg,

                MicrochipNumber =
                    string.IsNullOrWhiteSpace(model.MicrochipNumber)
                        ? null : model.MicrochipNumber.Trim(),

                Notes = string.IsNullOrWhiteSpace(model.Notes)
                    ? null : model.Notes.Trim(),

                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            };

            _context.Pets.Add(pet);

            await _context.SaveChangesAsync();

            return ServiceResult.Success();
        });
    }

    // Mevcut evcil hayvan bilgilerini güncelle.
    public async Task<ServiceResult> UpdatePetAsync(
        ClaimsPrincipal actor,
        int id,
        PetFormViewModel model)
    {
        if (actor.Identity?.IsAuthenticated != true)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Unauthorized,
                "Oturum açmanız gerekiyor.");
        }

        if (!CanManagePets(actor))
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Forbidden,
                "Evcil hayvan düzenleme yetkiniz bulunmamaktadır.");
        }

        // Doğum tarihi ile aşı kayıtları arasındaki tutarlılığı BEGIN IMMEDIATE altında koruyoruz.
        return await SqliteWriteTransactionHelper.ExecuteAsync(_context, async _ =>
        {
            bool canManage = await _ownershipService
                .CanManagePetAsync(actor, id);

            if (!canManage)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.Forbidden,
                    "Bu evcil hayvanı düzenleme yetkiniz yok.");
            }

            var pet = await _context.Pets
                .SingleOrDefaultAsync(p => p.Id == id);

            if (pet == null)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.NotFound,
                    "Evcil hayvan bulunamadı.");
            }

            // Ortak veri doğrulama metodunu çalıştır.
            var validationResult = await ValidatePetAsync(
                model, id);

            if (!validationResult.Succeeded)
            {
                return validationResult;
            }

            if (model.BirthDate is DateOnly birthDate)
            {
                bool hasEarlierVaccinations =
                    await _context.VaccinationRecords.AnyAsync(
                        v => v.PetId == id &&
                             v.AdministeredDate < birthDate);

                if (hasEarlierVaccinations)
                {
                    return ServiceResult.Failure(
                        ServiceStatusCode.ValidationError,
                        "Doğum tarihi, mevcut aşı kayıtlarının uygulama tarihinden sonra olamaz.");
                }
            }

            // Yalnızca düzenlenmesine izin verilen alanları güncelle.
            pet.Name = model.Name.Trim();
            pet.Species = model.Species.Trim();

            pet.Breed = string.IsNullOrWhiteSpace(model.Breed)
                ? null : model.Breed.Trim();

            pet.Gender = string.IsNullOrWhiteSpace(model.Gender)
                ? null : model.Gender.Trim();

            pet.BirthDate = model.BirthDate;
            pet.WeightKg = model.WeightKg;

            pet.MicrochipNumber =
                string.IsNullOrWhiteSpace(model.MicrochipNumber)
                    ? null : model.MicrochipNumber.Trim();

            pet.Notes = string.IsNullOrWhiteSpace(model.Notes)
                ? null : model.Notes.Trim();

            await _context.SaveChangesAsync();

            return ServiceResult.Success();
        });
    }

    // Evcil hayvan kaydını pasifleştir.
    public async Task<ServiceResult> DeactivatePetAsync(
        ClaimsPrincipal actor,
        int id)
    {
        if (actor.Identity?.IsAuthenticated != true)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Unauthorized,
                "Oturum açmanız gerekiyor.");
        }

        if (!CanManagePets(actor))
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Forbidden,
                "Evcil hayvan pasifleştirme yetkiniz yok.");
        }

        // Eş zamanlı randevu veya aşı kaydı oluşturma sırasında pasif hayvanda aktif randevu
        // kalması (TOCTOU) riskini önlemek için BEGIN IMMEDIATE altında atomik yürütüyoruz.
        return await SqliteWriteTransactionHelper.ExecuteAsync(_context, async _ =>
        {
            bool canManage = await _ownershipService
                .CanManagePetAsync(actor, id);

            if (!canManage)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.Forbidden,
                    "Bu evcil hayvanı pasifleştirme yetkiniz yok.");
            }

            var pet = await _context.Pets
                .SingleOrDefaultAsync(p => p.Id == id);

            if (pet == null)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.NotFound,
                    "Evcil hayvan bulunamadı.");
            }

            // Hayvan zaten pasifse tekrar işlem yapma.
            if (!pet.IsActive)
            {
                return ServiceResult.Success();
            }

            DateTime now = DateTime.UtcNow;

            // Devam eden ve gelecekteki aktif randevuları kontrol et.
            bool hasActiveAppointments =
                await _context.Appointments.AnyAsync(a =>
                    a.PetId == id &&
                    a.EndTimeUtc > now &&
                    (a.Status == AppointmentStatus.Pending ||
                     a.Status == AppointmentStatus.Approved));

            if (hasActiveAppointments)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.Conflict,
                    "Bekleyen veya onaylanmış randevusu bulunan " +
                    "evcil hayvan pasifleştirilemez.");
            }

            // Kaydı silmeden pasifleştir.
            pet.IsActive = false;

            await _context.SaveChangesAsync();

            return ServiceResult.Success();
        });
    }

}
