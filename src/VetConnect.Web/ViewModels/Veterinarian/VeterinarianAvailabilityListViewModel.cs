
namespace VetConnect.Web.ViewModels.Veterinarian;

public class VeterinarianAvailabilityListViewModel
{
    public int VeterinarianId { get; set; }

    public string VeterinarianName { get; set; } = string.Empty;

    public bool CanManage { get; set; }

    public List<VeterinarianAvailabilityViewModel>
        Availabilities
    { get; set; } = new();
}
