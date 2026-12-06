using System.ComponentModel.DataAnnotations;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Services;

namespace VetConnect.Web.DTOs;

// POST /api/appointments istek DTO'sudur. Fiyat, hizmet süresi, sahip kullanıcı kimliği
// veya randevu durumu gibi sunucu tarafından belirlenmesi gereken alanları kesinlikle kabul etmez.
public sealed class CreateAppointmentApiRequest
{
    [Required(ErrorMessage = "Evcil hayvan kimliği (petId) zorunludur.")]
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir evcil hayvan kimliği girilmelidir.")]
    public int PetId { get; set; }

    [Required(ErrorMessage = "Veteriner kimliği (veterinarianId) zorunludur.")]
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir veteriner kimliği girilmelidir.")]
    public int VeterinarianId { get; set; }

    [Required(ErrorMessage = "Hizmet kimliği (serviceId) zorunludur.")]
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir hizmet kimliği girilmelidir.")]
    public int ServiceId { get; set; }

    [Required(ErrorMessage = "Randevu başlangıç zamanı (startTimeUtc) zorunludur.")]
    public DateTime StartTimeUtc { get; set; }

    [MaxLength(500, ErrorMessage = "Başvuru notu en fazla 500 karakter olabilir.")]
    public string? OwnerNotes { get; set; }
}

// Liste yanıtlarında yalnızca özet alanlar döndürülür; muayene notları ve
// dahili Identity kullanıcı kimlikleri gereksiz yere paylaşılmaz.
public sealed class AppointmentSummaryApiResponse
{
    public int Id { get; init; }

    public int PetId { get; init; }

    public string PetName { get; init; } = string.Empty;

    public string PetSpecies { get; init; } = string.Empty;

    public int VeterinarianId { get; init; }

    public string VeterinarianName { get; init; } = string.Empty;

    public string? VeterinarianTitle { get; init; }

    public int ClinicId { get; init; }

    public string ClinicName { get; init; } = string.Empty;

    public string TimeZoneId { get; init; } = "Europe/Istanbul";

    public int ServiceId { get; init; }

    public string ServiceName { get; init; } = string.Empty;

    public DateTime StartTimeUtc { get; init; }

    public DateTime EndTimeUtc { get; init; }

    public DateTime StartTimeLocal { get; init; }

    public DateTime EndTimeLocal { get; init; }

    public int ServiceDurationMinutesSnapshot { get; init; }

    public decimal ServicePriceSnapshot { get; init; }

    public AppointmentStatus Status { get; init; }

    public static AppointmentSummaryApiResponse FromDetails(AppointmentDetailsDto dto) => new()
    {
        Id = dto.Id,
        PetId = dto.PetId,
        PetName = dto.PetName,
        PetSpecies = dto.PetSpecies,
        VeterinarianId = dto.VeterinarianId,
        VeterinarianName = dto.VeterinarianName,
        VeterinarianTitle = dto.VeterinarianTitle,
        ClinicId = dto.ClinicId,
        ClinicName = dto.ClinicName,
        TimeZoneId = dto.TimeZoneId,
        ServiceId = dto.ServiceId,
        ServiceName = dto.ServiceName,
        StartTimeUtc = dto.StartTimeUtc,
        EndTimeUtc = dto.EndTimeUtc,
        StartTimeLocal = dto.StartTimeLocal,
        EndTimeLocal = dto.EndTimeLocal,
        ServiceDurationMinutesSnapshot = dto.ServiceDurationMinutesSnapshot,
        ServicePriceSnapshot = dto.ServicePriceSnapshot,
        Status = dto.Status
    };
}

// Yetkisi doğrulanmış tekil randevu detay yanıtıdır.
// OwnerId, ConcurrencyStamp ve Identity güvenlik alanları bu DTO'ya alınmaz.
public sealed class AppointmentDetailApiResponse
{
    public int Id { get; init; }

    public int PetId { get; init; }

    public string PetName { get; init; } = string.Empty;

    public string PetSpecies { get; init; } = string.Empty;

    public string OwnerName { get; init; } = string.Empty;

    public int VeterinarianId { get; init; }

    public string VeterinarianName { get; init; } = string.Empty;

    public string? VeterinarianTitle { get; init; }

    public int ClinicId { get; init; }

    public string ClinicName { get; init; } = string.Empty;

    public string TimeZoneId { get; init; } = "Europe/Istanbul";

    public int ServiceId { get; init; }

    public string ServiceName { get; init; } = string.Empty;

    public DateTime StartTimeUtc { get; init; }

    public DateTime EndTimeUtc { get; init; }

    public DateTime StartTimeLocal { get; init; }

    public DateTime EndTimeLocal { get; init; }

    public int ServiceDurationMinutesSnapshot { get; init; }

    public decimal ServicePriceSnapshot { get; init; }

    public AppointmentStatus Status { get; init; }

    public string? OwnerNotes { get; init; }

    public string? ExaminationNotes { get; init; }

    public string? Diagnosis { get; init; }

    public string? TreatmentPlan { get; init; }

    public string? CancellationReason { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime? UpdatedAtUtc { get; init; }

    public static AppointmentDetailApiResponse FromDetails(AppointmentDetailsDto dto) => new()
    {
        Id = dto.Id,
        PetId = dto.PetId,
        PetName = dto.PetName,
        PetSpecies = dto.PetSpecies,
        OwnerName = dto.OwnerName,
        VeterinarianId = dto.VeterinarianId,
        VeterinarianName = dto.VeterinarianName,
        VeterinarianTitle = dto.VeterinarianTitle,
        ClinicId = dto.ClinicId,
        ClinicName = dto.ClinicName,
        TimeZoneId = dto.TimeZoneId,
        ServiceId = dto.ServiceId,
        ServiceName = dto.ServiceName,
        StartTimeUtc = dto.StartTimeUtc,
        EndTimeUtc = dto.EndTimeUtc,
        StartTimeLocal = dto.StartTimeLocal,
        EndTimeLocal = dto.EndTimeLocal,
        ServiceDurationMinutesSnapshot = dto.ServiceDurationMinutesSnapshot,
        ServicePriceSnapshot = dto.ServicePriceSnapshot,
        Status = dto.Status,
        OwnerNotes = dto.OwnerNotes,
        ExaminationNotes = dto.ExaminationNotes,
        Diagnosis = dto.Diagnosis,
        TreatmentPlan = dto.TreatmentPlan,
        CancellationReason = dto.CancellationReason,
        CreatedAtUtc = dto.CreatedAtUtc,
        UpdatedAtUtc = dto.UpdatedAtUtc
    };
}
