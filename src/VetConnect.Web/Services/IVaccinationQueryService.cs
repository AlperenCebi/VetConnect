using System.Security.Claims;
using VetConnect.Web.DTOs;

namespace VetConnect.Web.Services;

// Evcil hayvanların geçmiş ve yaklaşan aşı kayıtlarını sahiplik kontrolüyle sorgulamak için
// REST API ve gelecekteki MCP araçlarının ortaklaşa kullanacağı salt okunur servis sözleşmesidir.
// Aşı CRUD işlemleri Geliştirici B'nin sorumluluğundadır.
public interface IVaccinationQueryService
{
    Task<ServiceResult<ApiPagedResult<VaccinationRecordDto>>> GetPetVaccinationsAsync(
        ClaimsPrincipal actor,
        int petId,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<IReadOnlyList<UpcomingVaccinationDto>>> GetUpcomingVaccinationsAsync(
        ClaimsPrincipal actor,
        int petId,
        int daysAhead = 30,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<IReadOnlyList<AuthorizedPetMatchDto>>> FindAuthorizedPetsByNameAsync(
        ClaimsPrincipal actor,
        string petName,
        CancellationToken cancellationToken = default);
}
