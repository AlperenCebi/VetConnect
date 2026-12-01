namespace VetConnect.Web.Security;

// Yetkilendirme politikalarını sabit isimlerle tanımlıyoruz.
// İlerleyen aşamalarda rol bazlı erişim ile kaynak sahipliği (IDOR önleme) kuralları
// bu politika adları üzerinden MVC, REST API ve MCP katmanlarında ortaklaşa kullanılacaktır.
public static class AppPolicies
{
    public const string RequireAdmin = "RequireAdmin";
    public const string RequireVeterinarian = "RequireVeterinarian";
    public const string RequireMember = "RequireMember";
    public const string RequireClinicStaff = "RequireClinicStaff";
}
