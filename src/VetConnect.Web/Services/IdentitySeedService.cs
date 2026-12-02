using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Security;

namespace VetConnect.Web.Services;

// Sistem rollerini (Admin, Veterinarian, Member) uygulama başlangıcında tekrar
// çalıştırıldığında mükerrer kayıt üretmeden (idempotent) oluşturur.
// Demo yönetici hesabı ise güvenlik gereği yalnızca Development ortamında ve
// yerel User Secrets / ortam değişkenleri ile açıkça etkinleştirildiğinde oluşturulur.
public sealed class IdentitySeedService : IIdentitySeedService
{
    private readonly ApplicationDbContext _dbContext;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IOptions<DemoAdminOptions> _demoAdminOptions;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<IdentitySeedService> _logger;

    public IdentitySeedService(
        ApplicationDbContext dbContext,
        RoleManager<IdentityRole> roleManager,
        UserManager<ApplicationUser> userManager,
        IOptions<DemoAdminOptions> demoAdminOptions,
        IHostEnvironment environment,
        ILogger<IdentitySeedService> logger)
    {
        _dbContext = dbContext;
        _roleManager = roleManager;
        _userManager = userManager;
        _demoAdminOptions = demoAdminOptions;
        _environment = environment;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        // Veritabanı henüz migration ile oluşturulmadıysa başlangıç aşamasında
        // beklenmeyen hata fırlatmak yerine durumu kayıt altına alıp güvenli çıkış yapıyoruz.
        if (!await HasIdentitySchemaAsync(cancellationToken))
        {
            _logger.LogWarning("Identity tabloları henüz oluşturulmadığı için rol/hesap başlangıç tohumlaması atlandı.");
            return;
        }

        await EnsureRolesExistAsync();
        await EnsureDemoAdminIfAllowedAsync();
    }

    private async Task<bool> HasIdentitySchemaAsync(CancellationToken cancellationToken)
    {
        if (!await _dbContext.Database.CanConnectAsync(cancellationToken))
        {
            return false;
        }

        var connection = _dbContext.Database.GetDbConnection();
        var shouldClose = connection.State != System.Data.ConnectionState.Open;
        if (shouldClose)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'AspNetRoles' LIMIT 1;";
            var result = await command.ExecuteScalarAsync(cancellationToken);
            return result is not null;
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }
    }

    private async Task EnsureRolesExistAsync()
    {
        foreach (var roleName in AppRoles.All)
        {
            if (!await _roleManager.RoleExistsAsync(roleName))
            {
                var createRoleResult = await _roleManager.CreateAsync(new IdentityRole(roleName));
                if (!createRoleResult.Succeeded)
                {
                    var errors = string.Join(", ", createRoleResult.Errors.Select(e => e.Description));
                    throw new InvalidOperationException($"'{roleName}' rolü oluşturulamadı: {errors}");
                }
            }
        }
    }

    private async Task EnsureDemoAdminIfAllowedAsync()
    {
        var options = _demoAdminOptions.Value;
        if (!options.Enabled)
        {
            return;
        }

        // Üretim veya geliştirme dışı ortamlarda yapılandırma yanlışlıkla etkinleştirilse
        // bile zayıf demo yönetici hesabının oluşturulmasını kesin olarak engelliyoruz.
        if (!_environment.IsDevelopment())
        {
            _logger.LogWarning(
                "DemoAdmin seçeneği etkin olmasına rağmen ortam '{EnvironmentName}' olduğu için demo yönetici hesabı oluşturulmadı.",
                _environment.EnvironmentName);
            return;
        }

        var email = options.Email?.Trim();
        var password = options.Password;

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            _logger.LogWarning(
                "DemoAdmin etkin ancak yerel User Secrets veya ortam değişkenlerinde Email/Password tanımlı değil; işlem atlandı.");
            return;
        }

        var existingAdmin = await _userManager.FindByEmailAsync(email);
        if (existingAdmin is not null)
        {
            if (!await _userManager.IsInRoleAsync(existingAdmin, AppRoles.Admin))
            {
                await _userManager.AddToRoleAsync(existingAdmin, AppRoles.Admin);
            }

            return;
        }

        var demoAdmin = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = string.IsNullOrWhiteSpace(options.FullName) ? "VetConnect Demo Admin" : options.FullName.Trim(),
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        // Normal kullanıcıların güçlü parola politikasını zayıflatmamak için IdentityOptions
        // değiştirilmez. Demo admin parolası yalnızca Development ortamında Identity'nin kendi
        // PBKDF2 hash algoritmasıyla güvenli şekilde hashlenerek kullanıcıya atanır.
        demoAdmin.PasswordHash = _userManager.PasswordHasher.HashPassword(demoAdmin, password);

        var createResult = await _userManager.CreateAsync(demoAdmin);
        if (!createResult.Succeeded)
        {
            var errors = string.Join(", ", createResult.Errors.Select(e => e.Description));
            throw new InvalidOperationException($"Demo yönetici hesabı oluşturulamadı: {errors}");
        }

        var roleResult = await _userManager.AddToRoleAsync(demoAdmin, AppRoles.Admin);
        if (!roleResult.Succeeded)
        {
            var errors = string.Join(", ", roleResult.Errors.Select(e => e.Description));
            throw new InvalidOperationException($"Demo yönetici hesabına Admin rolü atanamadı: {errors}");
        }

        _logger.LogInformation("Yerel geliştirme ortamı için demo yönetici hesabı hazırlandı.");
    }
}
