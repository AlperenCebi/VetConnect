namespace VetConnect.Web.Models.Entities;

// Veteriner hekim ile uzmanlık alanı arasındaki çoka-çok ilişkiyi temsil eder.
// Bileşik birincil anahtar (VeterinarianId, SpecialtyId) ile aynı uzmanlığın tekrar atanması önlenir.
public class VeterinarianSpecialty
{
    public int VeterinarianId { get; set; }

    public int SpecialtyId { get; set; }

    public Veterinarian Veterinarian { get; set; } = null!;

    public Specialty Specialty { get; set; } = null!;
}
