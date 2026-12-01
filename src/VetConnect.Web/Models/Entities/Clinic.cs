using System.ComponentModel.DataAnnotations;

namespace VetConnect.Web.Models.Entities;

// Veteriner kliniğinin temel iletişim, saat dilimi ve çalışma profili bilgilerini tutar.
// TimeZoneId alanı sayesinde randevular veritabanında UTC olarak saklanırken,
// çalışma saatleri ve müsaitlik kontrolleri kliniğin yerel saat dilimine göre tutarlı hesaplanır.
public class Clinic
{
    public int Id { get; set; }

    [Required]
    [MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [MaxLength(300)]
    public string Address { get; set; } = string.Empty;

    [Required]
    [MaxLength(30)]
    public string Phone { get; set; } = string.Empty;

    [EmailAddress]
    [MaxLength(150)]
    public string? Email { get; set; }

    [MaxLength(1000)]
    public string? Description { get; set; }

    [Required]
    [MaxLength(64)]
    public string TimeZoneId { get; set; } = "Europe/Istanbul";

    public bool IsActive { get; set; } = true;

    public ICollection<ClinicWorkingHour> WorkingHours { get; set; } = new List<ClinicWorkingHour>();

    public ICollection<Service> Services { get; set; } = new List<Service>();

    public ICollection<Veterinarian> Veterinarians { get; set; } = new List<Veterinarian>();
}
