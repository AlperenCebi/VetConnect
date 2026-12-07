
using System.ComponentModel.DataAnnotations;

namespace VetConnect.Web.ViewModels.Veterinarian;

public class VeterinarianCreateViewModel
{
    [Required(ErrorMessage = "Ad soyad zorunludur.")]
    [StringLength(120)]
    [Display(Name = "Ad Soyad")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "E-posta adresi zorunludur.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi giriniz.")]
    [StringLength(256)]
    [Display(Name = "E-posta")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Parola zorunludur.")]
    [MinLength(8, ErrorMessage = "Parola en az 8 karakter olmalıdır.")]
    [DataType(DataType.Password)]
    [Display(Name = "Parola")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Parola tekrarını giriniz.")]
    [DataType(DataType.Password)]
    [Compare(nameof(Password),
        ErrorMessage = "Parolalar eşleşmiyor.")]
    [Display(Name = "Parola Tekrar")]
    public string ConfirmPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Ruhsat numarası zorunludur.")]
    [StringLength(50)]
    [Display(Name = "Ruhsat Numarası")]
    public string LicenseNumber { get; set; } = string.Empty;

    [StringLength(50)]
    [Display(Name = "Unvan")]
    public string? Title { get; set; }

    [StringLength(1000)]
    [Display(Name = "Biyografi")]
    public string? Biography { get; set; }
}
