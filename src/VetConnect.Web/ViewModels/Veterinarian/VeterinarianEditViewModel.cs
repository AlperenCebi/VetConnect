
using System.ComponentModel.DataAnnotations;

namespace VetConnect.Web.ViewModels.Veterinarian;

public class VeterinarianEditViewModel
{
    [Required(ErrorMessage = "Ad soyad zorunludur.")]
    [StringLength(120)]
    [Display(Name = "Ad Soyad")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Ruhsat numarası zorunludur.")]
    [StringLength(50)]
    [Display(Name = "Ruhsat Numarası")]
    public string LicenseNumber { get; set; } = string.Empty;

    [StringLength(50)]
    [Display(Name = "Unvan")]
    public string? Title { get; set; }

    [StringLength(1000)]
    [Display(Name = "Biyografi")]
    public string? Biography { get; set; }
}
