namespace VetConnect.Web.Security;

// Sistemdeki tüm rol isimlerini tek bir merkezi sınıfta topluyoruz.
// Böylece Controller, servis, REST API ve MCP katmanlarında ham metin (magic string)
// kullanımı nedeniyle oluşabilecek yazım hataları ve yetkilendirme açıkları önlenir.
public static class AppRoles
{
    public const string Admin = "Admin";
    public const string Veterinarian = "Veterinarian";
    public const string Member = "Member";

    public static readonly IReadOnlyList<string> All = [Admin, Veterinarian, Member];

    // Kimlik doğrulama ve yetkilendirmede ASCII-güvenli İngilizce rol adları kullanılırken,
    // arayüzde kullanıcıya Türkçe karşılıklarını göstermek için bu eşleme kullanılır.
    public static readonly IReadOnlyDictionary<string, string> DisplayNames = new Dictionary<string, string>
    {
        [Admin] = "Yönetici",
        [Veterinarian] = "Veteriner",
        [Member] = "Üye"
    };
}
