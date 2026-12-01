using System.ComponentModel.DataAnnotations;

namespace VetConnect.Web.Models.Entities;

// Evcil hayvanın aşı geçmişini ve bir sonraki aşı hatırlatma tarihini saklar.
// Veteriner kliniği dışında uygulanmış geçmiş aşıların da kayıt altına alınabilmesi için
// VeterinarianId alanı isteğe bağlı (nullable) bırakılmıştır.
public class VaccinationRecord
{
    public int Id { get; set; }

    public int PetId { get; set; }

    public int? VeterinarianId { get; set; }

    [Required]
    [MaxLength(120)]
    public string VaccineName { get; set; } = string.Empty;

    public DateOnly AdministeredDate { get; set; }

    public DateOnly? NextDueDate { get; set; }

    [MaxLength(60)]
    public string? BatchNumber { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public Pet Pet { get; set; } = null!;

    public Veterinarian? Veterinarian { get; set; }
}
