namespace VetConnect.Web.DTOs;

public sealed class NamedItemDto
{
    public int Id { get; init; }

    public string Name { get; init; } = string.Empty;
}

public sealed class ServiceBriefDto
{
    public int Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public int DurationMinutes { get; init; }

    public decimal Price { get; init; }
}

// Veteriner sorgulama uç noktasının güvenli DTO çıktısıdır.
// ApplicationUser.Email, PhoneNumber, PasswordHash, SecurityStamp gibi
// kişisel iletişim ve Identity iç alanları bilinçli olarak dışarıda bırakılır.
public sealed class VeterinarianSummaryDto
{
    public int Id { get; init; }

    public string FullName { get; init; } = string.Empty;

    public string? Title { get; init; }

    public string? Biography { get; init; }

    public int ClinicId { get; init; }

    public string ClinicName { get; init; } = string.Empty;

    public IReadOnlyList<NamedItemDto> Specialties { get; init; } = [];

    public IReadOnlyList<ServiceBriefDto> Services { get; init; } = [];
}
