using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VetConnect.Web.Data;

namespace VetConnect.Tests;

// Entegrasyon testlerinin yerel geliştirme veritabanına (vetconnect.db) dokunmadan,
// her test sınıfı için izole ve migration uygulanmış geçici bir SQLite dosyasıyla çalışmasını sağlar.
public sealed class TestWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _tempDbPath;
    private readonly string _environmentName;
    private readonly Dictionary<string, string?> _extraConfig;

    // xUnit IClassFixture kuralı gereği sınıf yalnızca tek bir public parametresiz kurucu tanımlar;
    // özel ortam/yapılandırma senaryoları için internal kurucu kullanılır.
    public TestWebApplicationFactory()
        : this("Development", null)
    {
    }

    internal TestWebApplicationFactory(
        string environmentName,
        Dictionary<string, string?>? extraConfig = null)
    {
        _environmentName = environmentName;
        _extraConfig = extraConfig ?? new Dictionary<string, string?>();
        _tempDbPath = Path.Combine(Path.GetTempPath(), $"vetconnect_webtest_{Guid.NewGuid():N}.db");

        // Program.cs başlangıç tohumlamasının (IdentitySeedService) gerçek bir şema üzerinde
        // çalışabilmesi için geçici SQLite veritabanına ilk migration'ı önceden uyguluyoruz.
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(ConnectionString)
            .Options;

        using var dbContext = new ApplicationDbContext(options);
        dbContext.Database.Migrate();
    }

    public string ConnectionString => $"Data Source={_tempDbPath};Foreign Keys=True";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environmentName);

        // UseSetting değerleri WebApplication.CreateBuilder aşamasında doğrudan okunur;
        // böylece Program.cs içindeki başlangıç DbContext ve DemoAdmin yapılandırması
        // mutlaka bu testin geçici veritabanını ve ayarlarını kullanır.
        builder.UseSetting("ConnectionStrings:DefaultConnection", ConnectionString);
        builder.UseSetting("ClinicSeed:Enabled", "false");
        builder.UseSetting("DemoAdmin:Enabled", "false");
        builder.UseSetting("DemoAdmin:Email", "");
        builder.UseSetting("DemoAdmin:Password", "");
        builder.UseSetting("DemoAdmin:FullName", "");
        foreach (var pair in _extraConfig)
        {
            builder.UseSetting(pair.Key, pair.Value);
        }

        builder.ConfigureAppConfiguration((_, configBuilder) =>
        {
            var settings = new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = ConnectionString,
                ["ClinicSeed:Enabled"] = "false",
                ["DemoAdmin:Enabled"] = "false",
                ["DemoAdmin:Email"] = "",
                ["DemoAdmin:Password"] = "",
                ["DemoAdmin:FullName"] = ""
            };

            foreach (var pair in _extraConfig)
            {
                settings[pair.Key] = pair.Value;
            }

            configBuilder.AddInMemoryCollection(settings);
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlite(ConnectionString));
        });
    }

    // HTML form yanıtından ASP.NET Core Anti-Forgery Token değerini güvenli biçimde çıkarır.
    public static string ExtractAntiForgeryToken(string html)
    {
        var match = Regex.Match(
            html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
            RegexOptions.IgnoreCase);

        if (!match.Success)
        {
            throw new InvalidOperationException("HTML yanıtında __RequestVerificationToken bulunamadı.");
        }

        return match.Groups[1].Value;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools();

        if (File.Exists(_tempDbPath))
        {
            try
            {
                File.Delete(_tempDbPath);
            }
            catch (IOException)
            {
                // Windows dosya tutamacı gecikmesinde test kapanışını bozmamak için yutulur.
            }
        }
    }
}
