using System.Security.Claims;

namespace VetConnect.Web.Services;

// MVC Controller, REST API ve MCP katmanlarının ortaklaşa kullanacağı
// kaynak sahipliği ve IDOR (Insecure Direct Object Reference) koruma sözleşmesidir.
// Bir kullanıcının URL'deki veya istek gövdesindeki ID değerini değiştirerek
// başkasına ait hayvan, aşı, randevu veya müsaitlik kayıtlarına erişmesini engeller.
public interface IResourceOwnershipService
{
    string? GetCurrentUserId(ClaimsPrincipal? user);

    Task<int?> GetCurrentVeterinarianIdAsync(
        ClaimsPrincipal? user,
        CancellationToken cancellationToken = default);

    Task<bool> CanViewPetAsync(
        ClaimsPrincipal? user,
        int petId,
        CancellationToken cancellationToken = default);

    Task<bool> CanManagePetAsync(
        ClaimsPrincipal? user,
        int petId,
        CancellationToken cancellationToken = default);

    Task<bool> CanViewVaccinationRecordsAsync(
        ClaimsPrincipal? user,
        int petId,
        CancellationToken cancellationToken = default);

    Task<bool> CanRecordVaccinationAsync(
        ClaimsPrincipal? user,
        int petId,
        CancellationToken cancellationToken = default);

    Task<bool> CanBookAppointmentForPetAsync(
        ClaimsPrincipal? user,
        int petId,
        CancellationToken cancellationToken = default);

    Task<bool> CanViewAppointmentAsync(
        ClaimsPrincipal? user,
        int appointmentId,
        CancellationToken cancellationToken = default);

    Task<bool> CanDecideAppointmentAsync(
        ClaimsPrincipal? user,
        int appointmentId,
        CancellationToken cancellationToken = default);

    Task<bool> CanCancelAppointmentAsync(
        ClaimsPrincipal? user,
        int appointmentId,
        CancellationToken cancellationToken = default);

    Task<bool> CanEditExaminationNotesAsync(
        ClaimsPrincipal? user,
        int appointmentId,
        CancellationToken cancellationToken = default);

    Task<bool> CanManageVeterinarianAvailabilityAsync(
        ClaimsPrincipal? user,
        int veterinarianId,
        CancellationToken cancellationToken = default);
}
