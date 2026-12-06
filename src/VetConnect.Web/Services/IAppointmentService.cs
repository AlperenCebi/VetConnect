using System.Security.Claims;

namespace VetConnect.Web.Services;

// MVC Controller, REST API ve MCP araçlarının randevu iş kurallarını tek merkezden
// tüketmesi için tanımlanmış ortak randevu servis sözleşmesidir.
// Çakışma kontrolü, çalışma saati doğrulaması, eş zamanlılık kilidi, durum geçişleri
// ve kaynak sahipliği kontrolleri yalnızca bu servis uygulaması içinde yaşar.
public interface IAppointmentService
{
    Task<ServiceResult<IReadOnlyList<AvailableVeterinarianSlotsDto>>> GetAvailableSlotsAsync(
        AvailableSlotQuery query,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<AppointmentDetailsDto>> CreateAppointmentAsync(
        ClaimsPrincipal actor,
        CreateAppointmentRequest request,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<IReadOnlyList<AppointmentDetailsDto>>> GetAppointmentsAsync(
        ClaimsPrincipal actor,
        AppointmentFilter? filter = null,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<AppointmentDetailsDto>> GetAppointmentByIdAsync(
        ClaimsPrincipal actor,
        int appointmentId,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<AppointmentDetailsDto>> UpdateAppointmentAsync(
        ClaimsPrincipal actor,
        int appointmentId,
        UpdateAppointmentRequest request,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<AppointmentDetailsDto>> ApproveAppointmentAsync(
        ClaimsPrincipal actor,
        int appointmentId,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<AppointmentDetailsDto>> RejectAppointmentAsync(
        ClaimsPrincipal actor,
        int appointmentId,
        string? reason = null,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<AppointmentDetailsDto>> CancelAppointmentAsync(
        ClaimsPrincipal actor,
        int appointmentId,
        string? reason = null,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<AppointmentDetailsDto>> CompleteAppointmentAsync(
        ClaimsPrincipal actor,
        int appointmentId,
        CancellationToken cancellationToken = default);

    Task<ServiceResult> DeleteAppointmentAsync(
        ClaimsPrincipal actor,
        int appointmentId,
        CancellationToken cancellationToken = default);
}
