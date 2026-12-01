using System.ComponentModel.DataAnnotations;
using VetConnect.Web.Models.Enums;

namespace VetConnect.Web.Models.Entities;

// Bir evcil hayvan, veteriner hekim ve hizmet arasındaki randevu ile muayene kaydını temsil eder.
// Hizmetin süresi veya ücreti daha sonra değişse bile randevu anındaki mali/süre bilgisini
// korumak için ServiceDurationMinutesSnapshot ve ServicePriceSnapshot alanları saklanır.
// ExaminationNotes, Diagnosis ve TreatmentPlan alanları yalnızca ilgili randevunun
// yetkili veterineri tarafından güncellenmelidir.
public class Appointment
{
    public int Id { get; set; }

    public int PetId { get; set; }

    public int VeterinarianId { get; set; }

    public int ServiceId { get; set; }

    // Tüm randevu zamanları saat dilimi belirsizliğini önlemek için UTC olarak saklanır;
    // arayüzde ve çalışma saati kontrollerinde kliniğin TimeZoneId bilgisiyle dönüştürülür.
    public DateTime StartTimeUtc { get; set; }

    public DateTime EndTimeUtc { get; set; }

    [Range(5, 480)]
    public int ServiceDurationMinutesSnapshot { get; set; }

    [Range(0, 1000000)]
    public decimal ServicePriceSnapshot { get; set; }

    public AppointmentStatus Status { get; set; } = AppointmentStatus.Pending;

    [MaxLength(500)]
    public string? OwnerNotes { get; set; }

    [MaxLength(2000)]
    public string? ExaminationNotes { get; set; }

    [MaxLength(500)]
    public string? Diagnosis { get; set; }

    [MaxLength(1000)]
    public string? TreatmentPlan { get; set; }

    [MaxLength(300)]
    public string? CancellationReason { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAtUtc { get; set; }

    // SQLite'ta otomatik binary rowversion desteği bulunmadığından eş zamanlı
    // durum güncellemelerinde veri ezilmesini (lost update) önlemek için
    // EF Core concurrency token olarak Guid tabanlı ConcurrencyStamp kullanıyoruz.
    public Guid ConcurrencyStamp { get; set; } = Guid.NewGuid();

    public Pet Pet { get; set; } = null!;

    public Veterinarian Veterinarian { get; set; } = null!;

    public Service Service { get; set; } = null!;
}
