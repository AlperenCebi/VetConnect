
namespace VetConnect.Web.ViewModels.Pet;

public class PetDisplayViewModel
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Species { get; set; } = string.Empty;

    public string? Breed { get; set; }

    public string? Gender { get; set; }

    public DateOnly? BirthDate { get; set; }

    public decimal? WeightKg { get; set; }

    public string? MicrochipNumber { get; set; }

    public string? Notes { get; set; }

    public string OwnerName { get; set; } = string.Empty;

    public bool IsActive { get; set; }

    public bool CanManage { get; set; }
}
