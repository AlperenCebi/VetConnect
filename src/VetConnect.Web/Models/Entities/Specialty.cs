using System.ComponentModel.DataAnnotations;

namespace VetConnect.Web.Models.Entities;

// Veteriner hekimlerin uzmanlık alanlarını (ör. Dahiliye, Cerrahi, Dermatoloji) tutar.
// Çoka-çok ilişki VeterinarianSpecialty bağlantı tablosu üzerinden yönetilir.
public class Specialty
{
    public int Id { get; set; }

    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(400)]
    public string? Description { get; set; }

    public ICollection<VeterinarianSpecialty> VeterinarianSpecialties { get; set; } = new List<VeterinarianSpecialty>();
}
