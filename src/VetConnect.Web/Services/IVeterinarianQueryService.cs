using VetConnect.Web.DTOs;

namespace VetConnect.Web.Services;

// Aktif veteriner hekimlerin uzmanlık ve hizmet bilgileriyle filtrelenerek
// REST API ve gelecekteki MCP araçlarına güvenli DTO olarak sunulması sözleşmesidir.
public interface IVeterinarianQueryService
{
    Task<ServiceResult<ApiPagedResult<VeterinarianSummaryDto>>> GetActiveVeterinariansAsync(
        int? serviceId = null,
        int? specialtyId = null,
        int? clinicId = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);
}
