
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace VetConnect.Web.ViewModels.Veterinarian;

public class VeterinarianAssignmentViewModel
{
    [BindNever]
    public int VeterinarianId { get; set; }

    [BindNever]
    public string VeterinarianName { get; set; } = string.Empty;

    public List<int> SelectedIds { get; set; } = new();

    [BindNever]
    public List<SelectListItem> Options { get; set; } = new();
}
