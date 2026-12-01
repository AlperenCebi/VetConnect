using System.ComponentModel.DataAnnotations;

namespace VetConnect.Web.Models.Entities;

// Veteriner hekim profilini temsil eder ve Identity kullanıcı hesabıyla bire-bir (1:1) bağlanır.
// Bu bağlantı sayesinde muayene notu girişinde oturum açmış kullanıcının ilgili randevunun
// yetkili veterineri olup olmadığı sunucu tarafında kesin olarak doğrulanabilir.
public class Veterinarian
{
    public int Id { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;

    public int ClinicId { get; set; }

    [Required]
    [MaxLength(50)]
    public string LicenseNumber { get; set; } = string.Empty;

    [MaxLength(50)]
    public string? Title { get; set; }

    [MaxLength(1000)]
    public string? Biography { get; set; }

    public bool IsActive { get; set; } = true;

    public ApplicationUser User { get; set; } = null!;

    public Clinic Clinic { get; set; } = null!;

    public ICollection<VeterinarianSpecialty> VeterinarianSpecialties { get; set; } = new List<VeterinarianSpecialty>();

    public ICollection<VeterinarianService> VeterinarianServices { get; set; } = new List<VeterinarianService>();

    public ICollection<VeterinarianAvailability> Availabilities { get; set; } = new List<VeterinarianAvailability>();

    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();

    public ICollection<VaccinationRecord> VaccinationRecords { get; set; } = new List<VaccinationRecord>();
}
