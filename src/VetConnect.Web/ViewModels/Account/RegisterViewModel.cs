using System.ComponentModel.DataAnnotations;

namespace VetConnect.Web.ViewModels.Account;

// Kullanıcı kayıt formunun yalnızca izin verilen alanlarını tanımlar.
// Bilinçli olarak Role özelliği barındırmaz; böylece istemci tarafından
// "Role=Admin" veya "Role=Veterinarian" gönderilse dahi over-posting ile yetki yükseltilemez.
public sealed class RegisterViewModel
{
    [Required(ErrorMessage = "Ad ve soyad alanı zorunludur.")]
    [StringLength(120, MinimumLength = 2, ErrorMessage = "Ad ve soyad 2 ile 120 karakter arasında olmalıdır.")]
    [Display(Name = "Ad Soyad")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "E-posta alanı zorunludur.")]
    [EmailAddress(ErrorMessage = "Lütfen geçerli bir e-posta adresi girin.")]
    [MaxLength(256, ErrorMessage = "E-posta adresi en fazla 256 karakter olabilir.")]
    [Display(Name = "E-posta")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Parola alanı zorunludur.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Parola en az 8 karakter uzunluğunda olmalıdır.")]
    [DataType(DataType.Password)]
    [Display(Name = "Parola")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Parola doğrulama alanı zorunludur.")]
    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "Parola ve parola doğrulama alanları eşleşmiyor.")]
    [Display(Name = "Parola Doğrulama")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
