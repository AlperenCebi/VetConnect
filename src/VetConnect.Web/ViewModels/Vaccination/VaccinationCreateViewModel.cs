
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace VetConnect.Web.ViewModels.Vaccination;

public class VaccinationCreateViewModel
    : VaccinationFormViewModel
{
    [Required(ErrorMessage = "Evcil hayvan seçilmelidir.")]
    [Range(1, int.MaxValue,
        ErrorMessage = "Geçerli bir evcil hayvan seçilmelidir.")]
    [Display(Name = "Evcil Hayvan")]
    public int? PetId { get; set; }

    [Display(Name = "Veteriner")]
    public int? VeterinarianId { get; set; }

    [BindNever]
    public bool IsAdmin { get; set; }

    [BindNever]
    public List<SelectListItem> Pets { get; set; } = new();

    [BindNever]
    public List<SelectListItem> Veterinarians { get; set; } = new();
}
