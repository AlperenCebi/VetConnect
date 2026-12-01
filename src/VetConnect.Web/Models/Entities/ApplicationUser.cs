using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace VetConnect.Web.Models.Entities;

// ASP.NET Core Identity'nin temel kullanıcı sınıfını proje gereksinimlerine göre genişletiyoruz.
// Fiziksel silme yerine IsActive alanı ile hesap pasifleştirme desteklenir;
// böylece kullanıcıya bağlı evcil hayvan, aşı ve randevu geçmişi kontrolsüz biçimde kaybolmaz.
public class ApplicationUser : IdentityUser
{
    [Required]
    [MaxLength(120)]
    public string FullName { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public bool IsActive { get; set; } = true;

    public Veterinarian? VeterinarianProfile { get; set; }

    public ICollection<Pet> Pets { get; set; } = new List<Pet>();
}
