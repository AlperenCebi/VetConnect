
namespace VetConnect.Web.ViewModels.Vaccination;

public class VaccinationDisplayViewModel
{
    public int Id { get; set; }

    public int PetId { get; set; }

    public string PetName { get; set; } = string.Empty;

    public string OwnerName { get; set; } = string.Empty;

    public int? VeterinarianId { get; set; }

    public string? VeterinarianName { get; set; }

    public string VaccineName { get; set; } = string.Empty;

    public DateOnly AdministeredDate { get; set; }

    public DateOnly? NextDueDate { get; set; }

    public string? BatchNumber { get; set; }

    public string? Notes { get; set; }

    public bool CanManage { get; set; }
}
