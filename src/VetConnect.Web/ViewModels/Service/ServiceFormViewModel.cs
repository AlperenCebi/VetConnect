
using System.ComponentModel.DataAnnotations;

namespace VetConnect.Web.ViewModels.Service;

public class ServiceFormViewModel
{
    [Required(ErrorMessage = "Hizmet adı zorunludur.")]
    [StringLength(120, ErrorMessage = "Hizmet adı en fazla 120 karakter olabilir.")]
    [Display(Name = "Hizmet Adı")]
    public string Name { get; set; } = string.Empty;

    [StringLength(500, ErrorMessage = "Açıklama en fazla 500 karakter olabilir.")]
    [Display(Name = "Hizmet Açıklaması")]
    public string? Description { get; set; }

    [Required(ErrorMessage = "Hizmet süresi zorunludur.")]
    [Range(5, 480, ErrorMessage = "Hizmet süresi 5 ile 480 dakika arasında olmalıdır.")]
    [Display(Name = "Hizmet Süresi (Dakika)")]
    public int? DurationMinutes { get; set; }

    [Required(ErrorMessage = "Hizmet ücreti zorunludur.")]
    [Range(0, 1000000, ErrorMessage = "Hizmet ücreti 0 ile 1.000.000 TL arasında olmalıdır.")]
    [Display(Name = "Hizmet Ücreti (TL)")]
    public decimal? Price { get; set; }
}
