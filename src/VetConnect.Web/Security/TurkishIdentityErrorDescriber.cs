using Microsoft.AspNetCore.Identity;

namespace VetConnect.Web.Security;

// ASP.NET Core Identity'nin varsayılan İngilizce hata mesajlarını
// kullanıcı dostu ve tutarlı Türkçe mesajlara çevirir.
// Böylece kayıt ve hesap işlemlerinde doğrulama hataları anlaşılır biçimde sunulur.
public sealed class TurkishIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError DefaultError() => new()
    {
        Code = nameof(DefaultError),
        Description = "Beklenmeyen bir kimlik doğrulama hatası oluştu."
    };

    public override IdentityError ConcurrencyFailure() => new()
    {
        Code = nameof(ConcurrencyFailure),
        Description = "Kayıt başka bir işlem tarafından güncellendi. Lütfen tekrar deneyin."
    };

    public override IdentityError PasswordMismatch() => new()
    {
        Code = nameof(PasswordMismatch),
        Description = "Mevcut parola hatalı."
    };

    public override IdentityError InvalidToken() => new()
    {
        Code = nameof(InvalidToken),
        Description = "Doğrulama anahtarı geçersiz veya süresi dolmuş."
    };

    public override IdentityError InvalidUserName(string? userName) => new()
    {
        Code = nameof(InvalidUserName),
        Description = "Geçersiz kullanıcı adı."
    };

    public override IdentityError InvalidEmail(string? email) => new()
    {
        Code = nameof(InvalidEmail),
        Description = "Lütfen geçerli bir e-posta adresi girin."
    };

    public override IdentityError DuplicateUserName(string userName) => new()
    {
        Code = nameof(DuplicateUserName),
        Description = "Bu e-posta adresi ile daha önce kayıt oluşturulmuş."
    };

    public override IdentityError DuplicateEmail(string email) => new()
    {
        Code = nameof(DuplicateEmail),
        Description = "Bu e-posta adresi sistemde zaten kayıtlı."
    };

    public override IdentityError PasswordTooShort(int length) => new()
    {
        Code = nameof(PasswordTooShort),
        Description = $"Parola en az {length} karakter uzunluğunda olmalıdır."
    };

    public override IdentityError PasswordRequiresNonAlphanumeric() => new()
    {
        Code = nameof(PasswordRequiresNonAlphanumeric),
        Description = "Parola en az bir özel karakter içermelidir."
    };

    public override IdentityError PasswordRequiresDigit() => new()
    {
        Code = nameof(PasswordRequiresDigit),
        Description = "Parola en az bir rakam (0-9) içermelidir."
    };

    public override IdentityError PasswordRequiresLower() => new()
    {
        Code = nameof(PasswordRequiresLower),
        Description = "Parola en az bir küçük harf (a-z) içermelidir."
    };

    public override IdentityError PasswordRequiresUpper() => new()
    {
        Code = nameof(PasswordRequiresUpper),
        Description = "Parola en az bir büyük harf (A-Z) içermelidir."
    };

    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) => new()
    {
        Code = nameof(PasswordRequiresUniqueChars),
        Description = $"Parola en az {uniqueChars} farklı karakter içermelidir."
    };
}
