using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.DTOs;

namespace VetConnect.Web.Services;

// Aşı geçmişi ve yaklaşan aşı sorgularını merkezi kaynak sahipliği (IResourceOwnershipService)
// ve aktif kullanıcı kontrolü ile yürütür.
public sealed class VaccinationQueryService : IVaccinationQueryService
{
    private const int MaxPageSize = 50;
    private const int MaxUpcomingDays = 365;

    private readonly ApplicationDbContext _dbContext;
    private readonly IResourceOwnershipService _ownershipService;
    private readonly TimeProvider _timeProvider;

    public VaccinationQueryService(
        ApplicationDbContext dbContext,
        IResourceOwnershipService ownershipService,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _ownershipService = ownershipService;
        _timeProvider = timeProvider;
    }

    public async Task<ServiceResult<ApiPagedResult<VaccinationRecordDto>>> GetPetVaccinationsAsync(
        ClaimsPrincipal actor,
        int petId,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (petId <= 0)
        {
            return ServiceResult<ApiPagedResult<VaccinationRecordDto>>.Failure(
                ServiceStatusCode.ValidationError,
                "Geçerli bir evcil hayvan kimliği (petId) girilmelidir.");
        }

        if (page < 1)
        {
            return ServiceResult<ApiPagedResult<VaccinationRecordDto>>.Failure(
                ServiceStatusCode.ValidationError,
                "Sayfa numarası (page) en az 1 olmalıdır.");
        }

        if (pageSize < 1 || pageSize > MaxPageSize)
        {
            return ServiceResult<ApiPagedResult<VaccinationRecordDto>>.Failure(
                ServiceStatusCode.ValidationError,
                $"Sayfa boyutu (pageSize) 1 ile {MaxPageSize} arasında olmalıdır.");
        }

        var accessError = await EnsurePetVaccinationAccessAsync<ApiPagedResult<VaccinationRecordDto>>(
            actor, petId, cancellationToken);
        if (accessError is not null)
        {
            return accessError;
        }

        var query = _dbContext.VaccinationRecords
            .AsNoTracking()
            .Where(v => v.PetId == petId);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(v => v.AdministeredDate)
            .ThenByDescending(v => v.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(v => new VaccinationRecordDto
            {
                Id = v.Id,
                PetId = v.PetId,
                PetName = v.Pet.Name,
                VaccineName = v.VaccineName,
                AdministeredDate = v.AdministeredDate,
                NextDueDate = v.NextDueDate,
                BatchNumber = v.BatchNumber,
                Notes = v.Notes,
                AdministeredByVeterinarianName = v.Veterinarian != null ? v.Veterinarian.User.FullName : null
            })
            .ToListAsync(cancellationToken);

        return ServiceResult<ApiPagedResult<VaccinationRecordDto>>.Success(new ApiPagedResult<VaccinationRecordDto>
        {
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount,
            Items = items
        });
    }

    public async Task<ServiceResult<IReadOnlyList<UpcomingVaccinationDto>>> GetUpcomingVaccinationsAsync(
        ClaimsPrincipal actor,
        int petId,
        int daysAhead = 30,
        CancellationToken cancellationToken = default)
    {
        if (petId <= 0)
        {
            return ServiceResult<IReadOnlyList<UpcomingVaccinationDto>>.Failure(
                ServiceStatusCode.ValidationError,
                "Geçerli bir evcil hayvan kimliği (petId) girilmelidir.");
        }

        if (daysAhead < 1 || daysAhead > MaxUpcomingDays)
        {
            return ServiceResult<IReadOnlyList<UpcomingVaccinationDto>>.Failure(
                ServiceStatusCode.ValidationError,
                $"Yaklaşan aşı gün aralığı (days) 1 ile {MaxUpcomingDays} arasında olmalıdır.");
        }

        var accessError = await EnsurePetVaccinationAccessAsync<IReadOnlyList<UpcomingVaccinationDto>>(
            actor, petId, cancellationToken);
        if (accessError is not null)
        {
            return accessError;
        }

        var clinicTz = AppointmentService.ResolveClinicTimeZone("Europe/Istanbul");
        var today = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTimeFromUtc(_timeProvider.GetUtcNow().UtcDateTime, clinicTz));
        var cutoffDate = today.AddDays(daysAhead);

        // NextDueDate aralığı doğrudan veritabanında LINQ Where ile filtrelenir;
        // süresi geçmiş veya hedef aralıktan sonraki kayıtlar istemciye dönülmez.
        var rows = await _dbContext.VaccinationRecords
            .AsNoTracking()
            .Where(v =>
                v.PetId == petId &&
                v.NextDueDate.HasValue &&
                v.NextDueDate.Value >= today &&
                v.NextDueDate.Value <= cutoffDate)
            .OrderBy(v => v.NextDueDate)
            .ThenBy(v => v.VaccineName)
            .Select(v => new
            {
                v.Id,
                v.PetId,
                PetName = v.Pet.Name,
                v.VaccineName,
                v.AdministeredDate,
                NextDueDate = v.NextDueDate!.Value,
                VeterinarianName = v.Veterinarian != null ? v.Veterinarian.User.FullName : null
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(r => new UpcomingVaccinationDto
        {
            Id = r.Id,
            PetId = r.PetId,
            PetName = r.PetName,
            VaccineName = r.VaccineName,
            AdministeredDate = r.AdministeredDate,
            NextDueDate = r.NextDueDate,
            DaysUntilDue = r.NextDueDate.DayNumber - today.DayNumber,
            AdministeredByVeterinarianName = r.VeterinarianName
        }).ToList();

        return ServiceResult<IReadOnlyList<UpcomingVaccinationDto>>.Success(items);
    }

    public async Task<ServiceResult<IReadOnlyList<AuthorizedPetMatchDto>>> FindAuthorizedPetsByNameAsync(
        ClaimsPrincipal actor,
        string petName,
        CancellationToken cancellationToken = default)
    {
        var userId = _ownershipService.GetCurrentUserId(actor);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return ServiceResult<IReadOnlyList<AuthorizedPetMatchDto>>.Failure(
                ServiceStatusCode.Unauthorized,
                "Evcil hayvan aramak için oturum açmanız gerekmektedir.");
        }

        var userActive = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => (bool?)u.IsActive)
            .SingleOrDefaultAsync(cancellationToken);

        if (userActive != true)
        {
            return ServiceResult<IReadOnlyList<AuthorizedPetMatchDto>>.Failure(
                ServiceStatusCode.Unauthorized,
                "Kullanıcı hesabınız aktif değildir.");
        }

        var trimmedName = petName?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            return ServiceResult<IReadOnlyList<AuthorizedPetMatchDto>>.Failure(
                ServiceStatusCode.ValidationError,
                "Geçerli bir evcil hayvan adı girilmelidir.");
        }

        var isAdmin = actor.IsInRole(VetConnect.Web.Security.AppRoles.Admin);
        var currentVetId = await _ownershipService.GetCurrentVeterinarianIdAsync(actor, cancellationToken);

        // Üyeler yalnızca kendi hayvanlarını arayabilir; başka bir üyenin hayvan adını tahmin
        // ederek kayıt varlığını keşfetmesi veya aşı geçmişine ulaşması tamamen engellenir.
        var petsQuery = _dbContext.Pets.AsNoTracking();
        if (!isAdmin && !currentVetId.HasValue)
        {
            petsQuery = petsQuery.Where(p => p.OwnerId == userId);
        }

        var authorizedPets = await petsQuery
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Id)
            .Select(p => new AuthorizedPetMatchDto
            {
                Id = p.Id,
                Name = p.Name,
                Species = p.Species,
                Breed = p.Breed
            })
            .ToListAsync(cancellationToken);

        // SQLite'ta LOWER() yalnızca ASCII harflerde çalıştığı için Türkçe karakterleri
        // doğru eşleştirmek adına yetkili alt küme üzerinde büyük/küçük harf duyarsız eşleştirme yapıyoruz.
        var matches = authorizedPets
            .Where(p => string.Equals(p.Name.Trim(), trimmedName, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return ServiceResult<IReadOnlyList<AuthorizedPetMatchDto>>.Success(matches);
    }

    private async Task<ServiceResult<T>?> EnsurePetVaccinationAccessAsync<T>(
        ClaimsPrincipal? actor,
        int petId,
        CancellationToken cancellationToken)
    {
        var userId = _ownershipService.GetCurrentUserId(actor);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return ServiceResult<T>.Failure(
                ServiceStatusCode.Unauthorized,
                "Aşı kayıtlarına erişmek için oturum açmanız gerekmektedir.");
        }

        var userActive = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => (bool?)u.IsActive)
            .SingleOrDefaultAsync(cancellationToken);

        if (userActive != true)
        {
            return ServiceResult<T>.Failure(
                ServiceStatusCode.Unauthorized,
                "Kullanıcı hesabınız aktif değildir.");
        }

        var petExists = await _dbContext.Pets
            .AsNoTracking()
            .AnyAsync(p => p.Id == petId, cancellationToken);

        if (!petExists)
        {
            return ServiceResult<T>.Failure(
                ServiceStatusCode.NotFound,
                "Evcil hayvan kaydı bulunamadı.");
        }

        // Bir üye URL'deki petId değerini değiştirerek başka üyenin hayvanının
        // aşı geçmişini okuyamaz; sahiplik kontrolü burada zorunlu tutulur.
        if (!await _ownershipService.CanViewVaccinationRecordsAsync(actor, petId, cancellationToken))
        {
            return ServiceResult<T>.Failure(
                ServiceStatusCode.Forbidden,
                "Bu evcil hayvanın aşı kayıtlarını görüntüleme yetkiniz bulunmamaktadır.");
        }

        return null;
    }
}
