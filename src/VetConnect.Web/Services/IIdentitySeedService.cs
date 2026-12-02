namespace VetConnect.Web.Services;

// Uygulama başlangıcında sistem rollerinin ve (yalnızca açıkça yapılandırılmış
// yerel geliştirme ortamında) demo yönetici hesabının idempotent biçimde
// oluşturulmasını tanımlayan servis sözleşmesidir.
public interface IIdentitySeedService
{
    Task SeedAsync(CancellationToken cancellationToken = default);
}
