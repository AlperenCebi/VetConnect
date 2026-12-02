using System.ComponentModel.DataAnnotations;
using VetConnect.Web.Models.Enums;

namespace VetConnect.Web.Services;

// Belirli bir hizmet ve takvim günü için uygun veterinerleri ve boş saat dilimlerini
// sorgulamak üzere MVC, REST API ve MCP katmanlarının ortak kullandığı sorgu modelidir.
public sealed class AvailableSlotQuery
{
    [Range(1, int.MaxValue)]
    public int ServiceId { get; set; }

    public DateOnly Date { get; set; }

    public int? VeterinarianId { get; set; }
}

public sealed class AvailableTimeSlotDto
{
    public TimeOnly StartTimeLocal { get; init; }

    public TimeOnly EndTimeLocal { get; init; }

    public DateTime StartTimeUtc { get; init; }

    public DateTime EndTimeUtc { get; init; }
}

public sealed class AvailableVeterinarianSlotsDto
{
    public int VeterinarianId { get; init; }

    public string VeterinarianName { get; init; } = string.Empty;

    public string? Title { get; init; }

    public int ClinicId { get; init; }

    public string ClinicName { get; init; } = string.Empty;

    public string TimeZoneId { get; init; } = "Europe/Istanbul";

    public IReadOnlyList<AvailableTimeSlotDto> Slots { get; init; } = [];
}

// Randevu oluşturma isteği yalnızca istemcinin seçebileceği kimlik ve zaman bilgilerini içerir.
// Fiyat, hizmet süresi, sahip kullanıcı kimliği ve başlangıç durumu (Pending) bilinçli olarak
// bu modele dahil edilmez; daima sunucu tarafında veritabanından hesaplanır.
public sealed class CreateAppointmentRequest
{
    [Range(1, int.MaxValue)]
    public int PetId { get; set; }

    [Range(1, int.MaxValue)]
    public int VeterinarianId { get; set; }

    [Range(1, int.MaxValue)]
    public int ServiceId { get; set; }

    public DateTime StartTimeUtc { get; set; }

    [MaxLength(500)]
    public string? OwnerNotes { get; set; }
}

// Bekleyen (Pending) bir randevunun tarih/saat, veteriner, hizmet veya sahip notunu
// güncellemek için kullanılır. Hayvan sahipliği, ücret/süre ve durum kuralları sunucuda yeniden doğrulanır.
public sealed class UpdateAppointmentRequest
{
    [Range(1, int.MaxValue)]
    public int VeterinarianId { get; set; }

    [Range(1, int.MaxValue)]
    public int ServiceId { get; set; }

    public DateTime StartTimeUtc { get; set; }

    [MaxLength(500)]
    public string? OwnerNotes { get; set; }
}

public sealed class AppointmentFilter
{
    public AppointmentStatus? Status { get; set; }

    public DateOnly? FromDate { get; set; }

    public DateOnly? ToDate { get; set; }

    public int? PetId { get; set; }

    public int? VeterinarianId { get; set; }
}

// MVC, REST API ve MCP katmanlarına Entity nesnelerini doğrudan sızdırmadan
// hem zaman dilimi çözümlenmiş randevu bilgilerini hem de kullanıcının yapabileceği
// izinli aksiyonları tek bir sözleşmede sunar.
public sealed class AppointmentDetailsDto
{
    public int Id { get; init; }

    public int PetId { get; init; }

    public string PetName { get; init; } = string.Empty;

    public string PetSpecies { get; init; } = string.Empty;

    public string OwnerId { get; init; } = string.Empty;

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

    public bool CanEdit { get; init; }

    public bool CanApprove { get; init; }

    public bool CanReject { get; init; }

    public bool CanCancel { get; init; }

    public bool CanComplete { get; init; }

    public bool CanDelete { get; init; }
}
