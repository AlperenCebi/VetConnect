using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.DTOs;

namespace VetConnect.Web.Services;

// Aktif veteriner hekimleri yalnızca genel klinik profili alanlarıyla LINQ projection
// üzerinden sorgular; hassas Identity veya iletişim alanlarını bellek katmanına dahi çekmez.
public sealed class VeterinarianQueryService : IVeterinarianQueryService
{
    private const int MaxPageSize = 50;

    private readonly ApplicationDbContext _dbContext;

    public VeterinarianQueryService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<ServiceResult<ApiPagedResult<VeterinarianSummaryDto>>> GetActiveVeterinariansAsync(
        int? serviceId = null,
        int? specialtyId = null,
        int? clinicId = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (page < 1)
        {
            return ServiceResult<ApiPagedResult<VeterinarianSummaryDto>>.Failure(
                ServiceStatusCode.ValidationError,
                "Sayfa numarası (page) en az 1 olmalıdır.");
        }

        if (pageSize < 1 || pageSize > MaxPageSize)
        {
            return ServiceResult<ApiPagedResult<VeterinarianSummaryDto>>.Failure(
                ServiceStatusCode.ValidationError,
                $"Sayfa boyutu (pageSize) 1 ile {MaxPageSize} arasında olmalıdır.");
        }

        if ((serviceId.HasValue && serviceId.Value <= 0) ||
            (specialtyId.HasValue && specialtyId.Value <= 0) ||
            (clinicId.HasValue && clinicId.Value <= 0))
        {
            return ServiceResult<ApiPagedResult<VeterinarianSummaryDto>>.Failure(
                ServiceStatusCode.ValidationError,
                "Filtre kimlik parametreleri pozitif tam sayı olmalıdır.");
        }

        var query = _dbContext.Veterinarians
            .AsNoTracking()
            .Where(v => v.IsActive && v.User.IsActive && v.Clinic.IsActive);

        if (clinicId.HasValue)
        {
            query = query.Where(v => v.ClinicId == clinicId.Value);
        }

        if (serviceId.HasValue)
        {
            query = query.Where(v =>
                v.VeterinarianServices.Any(vs => vs.ServiceId == serviceId.Value && vs.Service.IsActive));
        }

        if (specialtyId.HasValue)
        {
            query = query.Where(v =>
                v.VeterinarianSpecialties.Any(vs => vs.SpecialtyId == specialtyId.Value));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        // Doğrudan DTO projection kullanarak hem N+1 sorgu riskini önlüyor hem de
        // ApplicationUser üzerindeki Email, PhoneNumber, PasswordHash gibi alanları dışlıyoruz.
        var items = await query
            .OrderBy(v => v.User.FullName)
            .ThenBy(v => v.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(v => new VeterinarianSummaryDto
            {
                Id = v.Id,
                FullName = v.User.FullName,
                Title = v.Title,
                Biography = v.Biography,
                ClinicId = v.ClinicId,
                ClinicName = v.Clinic.Name,
                Specialties = v.VeterinarianSpecialties
                    .OrderBy(vs => vs.Specialty.Name)
                    .Select(vs => new NamedItemDto
                    {
                        Id = vs.SpecialtyId,
                        Name = vs.Specialty.Name
                    })
                    .ToList(),
                Services = v.VeterinarianServices
                    .Where(vs => vs.Service.IsActive)
                    .OrderBy(vs => vs.Service.Name)
                    .Select(vs => new ServiceBriefDto
                    {
                        Id = vs.ServiceId,
                        Name = vs.Service.Name,
                        DurationMinutes = vs.Service.DurationMinutes,
                        Price = vs.Service.Price
                    })
                    .ToList()
            })
            .ToListAsync(cancellationToken);

        return ServiceResult<ApiPagedResult<VeterinarianSummaryDto>>.Success(new ApiPagedResult<VeterinarianSummaryDto>
        {
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount,
            Items = items
        });
    }
}
