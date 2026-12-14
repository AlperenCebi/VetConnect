
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace VetConnect.Web.ViewModels.Vaccination;

public class VaccinationFormViewModel
{
    [BindNever]
    public int Id { get; set; }

    [Required(ErrorMessage = "Aşı adı zorunludur.")]
    [StringLength(120,
        ErrorMessage = "Aşı adı en fazla 120 karakter olabilir.")]
    [Display(Name = "Aşı Adı")]
    public string VaccineName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Uygulama tarihi zorunludur.")]
    [DataType(DataType.Date)]
    [Display(Name = "Uygulama Tarihi")]
    public DateOnly? AdministeredDate { get; set; }

    [DataType(DataType.Date)]
    [Display(Name = "Sonraki Aşı Tarihi")]
    public DateOnly? NextDueDate { get; set; }

    [StringLength(60,
        ErrorMessage = "Seri numarası en fazla 60 karakter olabilir.")]
    [Display(Name = "Seri Numarası")]
    public string? BatchNumber { get; set; }

    [StringLength(500,
        ErrorMessage = "Notlar en fazla 500 karakter olabilir.")]
    [Display(Name = "Notlar")]
    public string? Notes { get; set; }

    [BindNever]
    public string PetName { get; set; } = string.Empty;
}
