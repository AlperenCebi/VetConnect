using System.ComponentModel.DataAnnotations;

namespace VetConnect.Web.Models.Entities;

// Bir üyeye (hayvan sahibine) ait evcil hayvan profilini temsil eder.
// OwnerId alanı tüm MVC, REST API ve MCP işlemlerinde veri sahipliği (IDOR önleme)
// kontrolünün temel dayanağıdır; kullanıcı yalnızca kendi hayvanına erişebilir.
public class Pet
{
    public int Id { get; set; }

    [Required]
    public string OwnerId { get; set; } = string.Empty;

    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [MaxLength(60)]
    public string Species { get; set; } = string.Empty;

    [MaxLength(80)]
    public string? Breed { get; set; }

    [MaxLength(20)]
    public string? Gender { get; set; }

    public DateOnly? BirthDate { get; set; }

    [Range(0.05, 500)]
    public decimal? WeightKg { get; set; }

    [MaxLength(50)]
    public string? MicrochipNumber { get; set; }

    [MaxLength(1000)]
    public string? Notes { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ApplicationUser Owner { get; set; } = null!;

    public ICollection<VaccinationRecord> VaccinationRecords { get; set; } = new List<VaccinationRecord>();

    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}
