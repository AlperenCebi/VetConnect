
namespace VetConnect.Web.ViewModels.Veterinarian;

public class VeterinarianDisplayViewModel
{
    public int Id { get; set; }

    public string FullName { get; set; } = string.Empty;

    public string? LicenseNumber { get; set; }

    public string? Title { get; set; }

    public string? Biography { get; set; }

    public string ClinicName { get; set; } = string.Empty;

    public bool IsActive { get; set; }
   
    public List<string> SpecialtyNames { get; set; } = new();

    public List<string> ServiceNames { get; set; } = new();
}
