namespace VetConnect.Web.DTOs;

// Evcil hayvanın geçmiş aşı kayıtlarını hassas iç sistem alanları olmadan
// hem REST API hem de gelecekteki MCP araçlarına sunan DTO modelidir.
public sealed class VaccinationRecordDto
{
    public int Id { get; init; }

    public int PetId { get; init; }

    public string PetName { get; init; } = string.Empty;

    public string VaccineName { get; init; } = string.Empty;

    public DateOnly AdministeredDate { get; init; }

    public DateOnly? NextDueDate { get; init; }

    public string? BatchNumber { get; init; }

    public string? Notes { get; init; }

    public string? AdministeredByVeterinarianName { get; init; }
}

public sealed class UpcomingVaccinationDto
{
    public int Id { get; init; }

    public int PetId { get; init; }

    public string PetName { get; init; } = string.Empty;

    public string VaccineName { get; init; } = string.Empty;

    public DateOnly AdministeredDate { get; init; }

    public DateOnly NextDueDate { get; init; }

    public int DaysUntilDue { get; init; }

    public string? AdministeredByVeterinarianName { get; init; }
}

// MCP asi_takvimi aracı gibi isimle evcil hayvan arayan akışlarda yalnızca
// oturum açmış kullanıcının yetkili olduğu eşleşmeleri döndüren özet DTO'dur.
public sealed class AuthorizedPetMatchDto
{
    public int Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public string Species { get; init; } = string.Empty;

    public string? Breed { get; init; }
}
