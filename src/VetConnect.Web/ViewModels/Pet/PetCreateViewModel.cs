
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace VetConnect.Web.ViewModels.Pet;

public class PetCreateViewModel : PetFormViewModel
{
    [Display(Name = "Hayvan Sahibi")]
    public string? OwnerId { get; set; }

    [BindNever]
    public bool IsAdmin { get; set; }

    [BindNever]
    public List<SelectListItem> Owners { get; set; } = new();
}
