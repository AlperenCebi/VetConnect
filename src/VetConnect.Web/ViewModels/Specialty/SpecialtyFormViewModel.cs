
using System.ComponentModel.DataAnnotations;

namespace VetConnect.Web.ViewModels.Specialty;

public class SpecialtyFormViewModel
{
    [Required(ErrorMessage = "Uzmanlık adı zorunludur.")]
    [StringLength(100, ErrorMessage = "Uzmanlık adı en fazla 100 karakter olabilir.")]
    [Display(Name = "Uzmanlık Adı")]
    public string Name { get; set; } = string.Empty;

    [StringLength(400, ErrorMessage = "Açıklama en fazla 400 karakter olabilir.")]
    [Display(Name = "Uzmanlık Açıklaması")]
    public string? Description { get; set; }
}
