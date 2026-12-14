
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace VetConnect.Web.ViewModels.Pet;

public class PetFormViewModel
{
    [BindNever]
    public int Id { get; set; }

    [Required(ErrorMessage = "Hayvanın adı zorunludur.")]
    [StringLength(100, ErrorMessage =
        "Hayvanın adı en fazla 100 karakter olabilir.")]
    [Display(Name = "Hayvanın Adı")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Hayvanın türü zorunludur.")]
    [StringLength(60, ErrorMessage =
        "Tür bilgisi en fazla 60 karakter olabilir.")]
    [Display(Name = "Tür")]
    public string Species { get; set; } = string.Empty;

    [StringLength(80, ErrorMessage =
        "Irk bilgisi en fazla 80 karakter olabilir.")]
    [Display(Name = "Irk")]
    public string? Breed { get; set; }

    [StringLength(20, ErrorMessage =
        "Cinsiyet bilgisi en fazla 20 karakter olabilir.")]
    [Display(Name = "Cinsiyet")]
    public string? Gender { get; set; }

    [DataType(DataType.Date)]
    [Display(Name = "Doğum Tarihi")]
    public DateOnly? BirthDate { get; set; }

    [Range(typeof(decimal), "0.05", "500",
        ParseLimitsInInvariantCulture = true,
        ErrorMessage = "Ağırlık 0,05 ile 500 kg arasında olmalıdır.")]
    [Display(Name = "Ağırlık (kg)")]
    public decimal? WeightKg { get; set; }

    [StringLength(50, ErrorMessage =
        "Mikroçip numarası en fazla 50 karakter olabilir.")]
    [Display(Name = "Mikroçip Numarası")]
    public string? MicrochipNumber { get; set; }

    [StringLength(1000, ErrorMessage =
        "Notlar en fazla 1000 karakter olabilir.")]
    [Display(Name = "Notlar")]
    public string? Notes { get; set; }
}
