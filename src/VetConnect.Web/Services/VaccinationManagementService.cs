
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Security;
using VetConnect.Web.ViewModels.Vaccination;

namespace VetConnect.Web.Services;

public class VaccinationManagementService
{
    private readonly ApplicationDbContext _context;
    private readonly IResourceOwnershipService _ownershipService;

    public VaccinationManagementService(
        ApplicationDbContext context,
        IResourceOwnershipService ownershipService)
    {
        _context = context;
        _ownershipService = ownershipService;
    }

    // Kullanıcı hesabının aktif olup olmadığını kontrol et.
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

    // Aşı yönetimi için kullanıcı yetkisini kontrol et.
    private async Task<bool> CanManageVaccinationsAsync(
        ClaimsPrincipal actor)
    {
        if (!await IsActiveUserAsync(actor))
        {
            return false;
        }

        if (actor.IsInRole(AppRoles.Admin))
        {
            return true;
        }

        int? veterinarianId = await _ownershipService
            .GetCurrentVeterinarianIdAsync(actor);

        return veterinarianId.HasValue;
    }

    // Aşı ekleme ekranının bilgilerini hazırla.
    public async Task<VaccinationCreateViewModel?>
        GetCreateModelAsync(
            ClaimsPrincipal actor,
            int? petId = null)
    {
        if (!await CanManageVaccinationsAsync(actor))
        {
            return null;
        }

        bool isAdmin = actor.IsInRole(AppRoles.Admin);

        var model = new VaccinationCreateViewModel
        {
            IsAdmin = isAdmin,
            PetId = petId
        };

        var timeZone = AppointmentService
            .ResolveClinicTimeZone("Europe/Istanbul");

        model.AdministeredDate = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.UtcNow, timeZone));

        // Yalnızca aktif hayvanları listele.
        model.Pets = await _context.Pets
            .AsNoTracking()
            .Where(p => p.IsActive)
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Owner.FullName)
            .Select(p => new SelectListItem
            {
                Value = p.Id.ToString(),
                Text = p.Name + " - " + p.Owner.FullName
            })
            .ToListAsync();

        // Önceden seçilmiş hayvanın yetkisini kontrol et.
        if (petId.HasValue)
        {
            bool canRecord = await _ownershipService
                .CanRecordVaccinationAsync(
                    actor, petId.Value);

            if (!canRecord)
            {
                return null;
            }
        }

        if (isAdmin)
        {
            // Admin aktif veterinerlerden birini seçebilir.
            model.Veterinarians =
                await _context.Veterinarians
                    .AsNoTracking()
                    .Where(v => v.IsActive &&
                                v.User.IsActive)
                    .OrderBy(v => v.User.FullName)
                    .Select(v => new SelectListItem
                    {
                        Value = v.Id.ToString(),
                        Text = v.User.FullName
                    })
                    .ToListAsync();
        }
        else
        {
            // Veteriner yalnızca kendi adına aşı kaydedebilir.
            model.VeterinarianId = await _ownershipService
                .GetCurrentVeterinarianIdAsync(actor);
        }

        return model;
    }

    private ServiceResult ValidateVaccination(
        VaccinationFormViewModel model)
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
                "Aşı bilgilerini kontrol ediniz.",
                validationResults.Select(v =>
                    v.ErrorMessage ?? "Geçersiz değer."));
        }

        if (model.AdministeredDate is not DateOnly administeredDate)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.ValidationError,
                "Aşı uygulama tarihi zorunludur.");
        }

        var timeZone = AppointmentService
            .ResolveClinicTimeZone("Europe/Istanbul");

        var today = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.UtcNow, timeZone));

        if (administeredDate > today)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.ValidationError,
                "Aşı uygulama tarihi gelecekte olamaz.");
        }

        if (model.NextDueDate.HasValue &&
            model.NextDueDate.Value <= administeredDate)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.ValidationError,
                "Sonraki aşı tarihi, uygulama tarihinden sonra olmalıdır.");
        }

        return ServiceResult.Success();
    }

    public async Task<ServiceResult> CreateVaccinationAsync(
        ClaimsPrincipal actor,
        VaccinationCreateViewModel model)
    {
        if (actor.Identity?.IsAuthenticated != true)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Unauthorized,
                "Oturum açmanız gerekiyor.");
        }

        // Eş zamanlı hayvan pasifleştirme veya doğum tarihi güncellemelerine karşı
        // aşı kaydı oluşturma işlemini BEGIN IMMEDIATE altında atomik yürütüyoruz.
        return await SqliteWriteTransactionHelper.ExecuteAsync(_context, async _ =>
        {
            if (!await CanManageVaccinationsAsync(actor))
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.Forbidden,
                    "Aşı kaydı oluşturma yetkiniz bulunmamaktadır.");
            }

            var validationResult = ValidateVaccination(model);

            if (!validationResult.Succeeded)
            {
                return validationResult;
            }

            if (model.PetId is not int petId || petId <= 0)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.ValidationError,
                    "Geçerli bir evcil hayvan seçilmelidir.");
            }

            // Hayvanın mevcut ve aktif olduğunu kontrol et.
            bool petExists = await _context.Pets.AnyAsync(
                p => p.Id == petId && p.IsActive);

            if (!petExists)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.ValidationError,
                    "Geçerli ve aktif bir evcil hayvan seçilmelidir.");
            }

            // Mevcut backend yetkilendirmesini kullan.
            bool canRecord = await _ownershipService
                .CanRecordVaccinationAsync(actor, petId);

            if (!canRecord)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.Forbidden,
                    "Bu evcil hayvana aşı kaydı ekleme yetkiniz yok.");
            }

            int? veterinarianId;

            if (actor.IsInRole(AppRoles.Admin))
            {
                veterinarianId = model.VeterinarianId;

                // Veteriner seçilmişse aktifliğini kontrol et.
                if (veterinarianId.HasValue)
                {
                    bool veterinarianExists =
                        await _context.Veterinarians.AnyAsync(
                            v => v.Id == veterinarianId.Value &&
                                 v.IsActive &&
                                 v.User.IsActive);

                    if (!veterinarianExists)
                    {
                        return ServiceResult.Failure(
                            ServiceStatusCode.ValidationError,
                            "Geçerli ve aktif bir veteriner seçilmelidir.");
                    }
                }
            }
            else
            {
                // Veteriner formdan gelen ID'yi kullanamaz.
                veterinarianId = await _ownershipService
                    .GetCurrentVeterinarianIdAsync(actor);

                if (!veterinarianId.HasValue)
                {
                    return ServiceResult.Failure(
                        ServiceStatusCode.Forbidden,
                        "Aktif veteriner hesabı bulunamadı.");
                }
            }

            var birthDateValidation = await ValidateBirthDateAsync(petId, model.AdministeredDate.GetValueOrDefault());

            if (!birthDateValidation.Succeeded)
            {
                return birthDateValidation;
            }

            var vaccination = new VaccinationRecord
            {
                PetId = petId,

                VeterinarianId = veterinarianId,

                VaccineName = model.VaccineName.Trim(),

                AdministeredDate =
                    model.AdministeredDate.GetValueOrDefault(),

                NextDueDate = model.NextDueDate,

                BatchNumber =
                    string.IsNullOrWhiteSpace(model.BatchNumber)
                        ? null
                        : model.BatchNumber.Trim(),

                Notes =
                    string.IsNullOrWhiteSpace(model.Notes)
                        ? null
                        : model.Notes.Trim(),

                CreatedAtUtc = DateTime.UtcNow
            };

            _context.VaccinationRecords.Add(vaccination);

            await _context.SaveChangesAsync();

            return ServiceResult.Success();
        });
    }
    private async Task<IQueryable<VaccinationDisplayViewModel>>
        GetVisibleVaccinationsAsync(ClaimsPrincipal actor)
    {
        var query = _context.VaccinationRecords
            .AsNoTracking();

        string? userId =
            _ownershipService.GetCurrentUserId(actor);

        bool isAdmin = false;
        int? veterinarianId = null;

        if (userId == null || !await IsActiveUserAsync(actor))
        {
            query = query.Where(v => false);
        }
        else
        {
            isAdmin = actor.IsInRole(AppRoles.Admin);

            veterinarianId = await _ownershipService
                .GetCurrentVeterinarianIdAsync(actor);

            if (!isAdmin && !veterinarianId.HasValue)
            {
                if (actor.IsInRole(AppRoles.Member))
                {
                    query = query.Where(
                        v => v.Pet.OwnerId == userId);
                }
                else
                {
                    query = query.Where(v => false);
                }
            }
        }

        return query.Select(v =>
            new VaccinationDisplayViewModel
            {
                Id = v.Id,

                PetId = v.PetId,

                PetName = v.Pet.Name,

                OwnerName = v.Pet.Owner.FullName,

                VeterinarianId = v.VeterinarianId,

                VeterinarianName = v.Veterinarian != null
                    ? v.Veterinarian.User.FullName
                    : null,

                VaccineName = v.VaccineName,

                AdministeredDate = v.AdministeredDate,

                NextDueDate = v.NextDueDate,

                BatchNumber = v.BatchNumber,

                Notes = v.Notes,

                CanManage = isAdmin ||
                    (veterinarianId.HasValue &&
                     v.VeterinarianId == veterinarianId)
            });
    }
    public async Task<List<VaccinationDisplayViewModel>>
    GetVaccinationsAsync(
        ClaimsPrincipal actor,
        int? petId = null)
    {
        var query = await GetVisibleVaccinationsAsync(actor);

        if (petId.HasValue)
        {
            query = query.Where(
                v => v.PetId == petId.Value);
        }

        return await query
            .OrderByDescending(v => v.AdministeredDate)
            .ThenByDescending(v => v.Id)
            .ToListAsync();
    }
    public async Task<List<VaccinationDisplayViewModel>>
    GetUpcomingVaccinationsAsync(
        ClaimsPrincipal actor,
        int? petId = null)
    {
        var timeZone = AppointmentService
            .ResolveClinicTimeZone("Europe/Istanbul");

        var today = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.UtcNow, timeZone));

        var endDate = today.AddDays(30);

        var query = await GetVisibleVaccinationsAsync(actor);

        if (petId.HasValue)
        {
            query = query.Where(
                v => v.PetId == petId.Value);
        }

        return await query
            .Where(v =>
                v.NextDueDate.HasValue &&
                v.NextDueDate.Value >= today &&
                v.NextDueDate.Value <= endDate)
            .OrderBy(v => v.NextDueDate)
            .ThenBy(v => v.VaccineName)
            .ToListAsync();
    }
    public async Task<VaccinationDisplayViewModel?>
    GetVaccinationByIdAsync(
        ClaimsPrincipal actor,
        int id)
    {
        var query = await GetVisibleVaccinationsAsync(actor);

        var model = await query.SingleOrDefaultAsync(
            v => v.Id == id);

        if (model == null)
        {
            return null;
        }

        bool canView = await _ownershipService
            .CanViewVaccinationRecordsAsync(
                actor, model.PetId);

        if (!canView)
        {
            return null;
        }

        return model;
    }

    public async Task<VaccinationFormViewModel?>
        GetEditModelAsync(ClaimsPrincipal actor, int id)
    {
        var vaccination = await GetVaccinationByIdAsync(
            actor, id);

        if (vaccination == null || !vaccination.CanManage)
        {
            return null;
        }

        return new VaccinationFormViewModel
        {
            Id = vaccination.Id,
            PetName = vaccination.PetName,
            VaccineName = vaccination.VaccineName,
            AdministeredDate = vaccination.AdministeredDate,
            NextDueDate = vaccination.NextDueDate,
            BatchNumber = vaccination.BatchNumber,
            Notes = vaccination.Notes
        };
    }

    public async Task<ServiceResult> UpdateVaccinationAsync(
        ClaimsPrincipal actor,
        int id,
        VaccinationFormViewModel model)
    {
        if (actor.Identity?.IsAuthenticated != true)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Unauthorized,
                "Oturum açmanız gerekiyor.");
        }

        return await SqliteWriteTransactionHelper.ExecuteAsync(_context, async _ =>
        {
            if (!await CanManageVaccinationsAsync(actor))
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.Forbidden,
                    "Aşı düzenleme yetkiniz bulunmamaktadır.");
            }

            var existingModel = await GetVaccinationByIdAsync(
                actor, id);

            if (existingModel == null)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.NotFound,
                    "Aşı kaydı bulunamadı.");
            }

            if (!existingModel.CanManage)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.Forbidden,
                    "Bu aşı kaydını düzenleme yetkiniz yok.");
            }

            var validationResult = ValidateVaccination(model);

            if (!validationResult.Succeeded)
            {
                return validationResult;
            }

            var vaccination = await _context.VaccinationRecords
                .SingleOrDefaultAsync(v => v.Id == id);

            if (vaccination == null)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.NotFound,
                    "Aşı kaydı bulunamadı.");
            }

            var birthDateValidation = await ValidateBirthDateAsync(vaccination.PetId, model.AdministeredDate.GetValueOrDefault());

            if (!birthDateValidation.Succeeded)
            {
                return birthDateValidation;
            }

            vaccination.VaccineName = model.VaccineName.Trim();

            vaccination.AdministeredDate =
                model.AdministeredDate.GetValueOrDefault();

            vaccination.NextDueDate = model.NextDueDate;

            vaccination.BatchNumber =
                string.IsNullOrWhiteSpace(model.BatchNumber)
                    ? null
                    : model.BatchNumber.Trim();

            vaccination.Notes =
                string.IsNullOrWhiteSpace(model.Notes)
                    ? null
                    : model.Notes.Trim();

            await _context.SaveChangesAsync();

            return ServiceResult.Success();
        });
    }

    public async Task<ServiceResult> DeleteVaccinationAsync(
        ClaimsPrincipal actor,
        int id)
    {
        if (actor.Identity?.IsAuthenticated != true)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.Unauthorized,
                "Oturum açmanız gerekiyor.");
        }

        return await SqliteWriteTransactionHelper.ExecuteAsync(_context, async _ =>
        {
            if (!await CanManageVaccinationsAsync(actor))
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.Forbidden,
                    "Aşı silme yetkiniz bulunmamaktadır.");
            }

            var existingModel = await GetVaccinationByIdAsync(
                actor, id);

            if (existingModel == null)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.NotFound,
                    "Aşı kaydı bulunamadı.");
            }

            if (!existingModel.CanManage)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.Forbidden,
                    "Bu aşı kaydını silme yetkiniz yok.");
            }

            var vaccination = await _context.VaccinationRecords
                .SingleOrDefaultAsync(v => v.Id == id);

            if (vaccination == null)
            {
                return ServiceResult.Failure(
                    ServiceStatusCode.NotFound,
                    "Aşı kaydı bulunamadı.");
            }

            _context.VaccinationRecords.Remove(vaccination);

            await _context.SaveChangesAsync();

            return ServiceResult.Success();
        });
    }
    private async Task<ServiceResult> ValidateBirthDateAsync(
        int petId, DateOnly administeredDate)
    {
        var birthDate = await _context.Pets
            .Where(p => p.Id == petId)
            .Select(p => p.BirthDate)
            .SingleOrDefaultAsync();

        if (birthDate.HasValue &&
            administeredDate < birthDate.Value)
        {
            return ServiceResult.Failure(
                ServiceStatusCode.ValidationError,
                "Aşı uygulama tarihi, evcil hayvanın doğum tarihinden önce olamaz.");
        }

        return ServiceResult.Success();
    }
}

