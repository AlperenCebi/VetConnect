using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using VetConnect.Web.Models.Entities;

namespace VetConnect.Web.Services;

// Yeni bir Identity kullanıcısı ile birlikte ona bağlı Veteriner profilini
// oluşturmak için kullanılan Admin-özel istek sözleşmesidir.
public sealed class CreateVeterinarianAccountRequest
{
    [Required]
    [MaxLength(120)]
    public string FullName { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [MaxLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;

    [Range(1, int.MaxValue)]
    public int ClinicId { get; set; }

    [Required]
    [MaxLength(50)]
    public string LicenseNumber { get; set; } = string.Empty;

    [MaxLength(50)]
    public string? Title { get; set; }

    [MaxLength(1000)]
    public string? Biography { get; set; }
}

// Mevcut bir aktif Identity kullanıcısını Veteriner rolüne yükseltip
// ilgili Veterinarian varlığıyla bire-bir bağlamak için kullanılan istek sözleşmesidir.
public sealed class LinkVeterinarianAccountRequest
{
    [Required]
    public string UserId { get; set; } = string.Empty;

    [Range(1, int.MaxValue)]
    public int ClinicId { get; set; }

    [Required]
    [MaxLength(50)]
    public string LicenseNumber { get; set; } = string.Empty;

    [MaxLength(50)]
    public string? Title { get; set; }

    [MaxLength(1000)]
    public string? Biography { get; set; }
}

// Veteriner hesaplarının yalnızca Admin yetkisiyle oluşturulması, mevcut kullanıcılarla
// ilişkilendirilmesi ve geçmiş kayıtlar korunarak pasifleştirilmesi için ortak servis sözleşmesidir.
// Geliştirici B'nin oluşturacağı yönetim ekranları ve REST API/MCP uç noktaları bu sözleşmeyi kullanır.
public interface IVeterinarianAccountService
{
    Task<ServiceResult<Veterinarian>> CreateVeterinarianAccountAsync(
        ClaimsPrincipal actor,
        CreateVeterinarianAccountRequest request,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<Veterinarian>> LinkExistingUserAsVeterinarianAsync(
        ClaimsPrincipal actor,
        LinkVeterinarianAccountRequest request,
        CancellationToken cancellationToken = default);

    Task<ServiceResult> DeactivateVeterinarianAccountAsync(
        ClaimsPrincipal actor,
        int veterinarianId,
        CancellationToken cancellationToken = default);
}
