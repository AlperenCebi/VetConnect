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
