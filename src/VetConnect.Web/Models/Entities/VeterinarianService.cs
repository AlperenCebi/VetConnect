namespace VetConnect.Web.Models.Entities;

// Hangi veteriner hekimin hangi klinik hizmetlerini verebildiğini tanımlar.
// Randevu oluştururken seçilen veterinerin talep edilen hizmeti gerçekten verip vermediği
// bu tablo üzerinden doğrulanır.
public class VeterinarianService
{
    public int VeterinarianId { get; set; }

    public int ServiceId { get; set; }

    public Veterinarian Veterinarian { get; set; } = null!;

    public Service Service { get; set; } = null!;
}
