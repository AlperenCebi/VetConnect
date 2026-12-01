namespace VetConnect.Web.Security;

// Ders sunumu veya yerel geliştirme ortamında örnek yönetici hesabı oluşturmak için
// kullanılan yapılandırma modelidir. Güvenlik gereği üretim (Production) ortamında
// etkinleştirilmemeli ve parola bilgisi asla kaynak koduna ya da Git'e yazılmamalıdır.
// Yerel değerler yalnızca `dotnet user-secrets` veya ortam değişkenleri ile sağlanmalıdır.
public sealed class DemoAdminOptions
{
    public const string SectionName = "DemoAdmin";

    public bool Enabled { get; set; }

    public string? Email { get; set; }

    public string? Password { get; set; }

    public string FullName { get; set; } = "VetConnect Demo Admin";
}
