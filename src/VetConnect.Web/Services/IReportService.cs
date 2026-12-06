using System.Security.Claims;
using VetConnect.Web.DTOs;

namespace VetConnect.Web.Services;

// Yönetici (Admin) rolüne özel hizmet bazlı randevu ve ücret snapshot raporlama sözleşmesidir.
public interface IReportService
{
    Task<ServiceResult<ServiceReportResponseDto>> GetServiceReportAsync(
        ClaimsPrincipal actor,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default);
}
