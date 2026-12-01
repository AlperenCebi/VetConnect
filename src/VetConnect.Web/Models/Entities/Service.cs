using System.ComponentModel.DataAnnotations;

namespace VetConnect.Web.Models.Entities;

// Kliniğin sunduğu muayene, aşılama, cerrahi vb. hizmetlerin güncel süre ve ücretini tanımlar.
// Hizmetin ücreti veya süresi ileride güncellense bile, geçmiş randevuların etkilenmemesi için
// randevu anındaki değerler Appointment tablosunda ayrıca snapshot olarak saklanır.
public class Service
{
    public int Id { get; set; }

    public int ClinicId { get; set; }

    [Required]
    [MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; set; }

    [Range(5, 480)]
    public int DurationMinutes { get; set; }

    [Range(0, 1000000)]
    public decimal Price { get; set; }

    public bool IsActive { get; set; } = true;

    public Clinic Clinic { get; set; } = null!;

    public ICollection<VeterinarianService> VeterinarianServices { get; set; } = new List<VeterinarianService>();

    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}
