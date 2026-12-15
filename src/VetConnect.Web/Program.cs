using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.AspNetCore;
using VetConnect.Web.Data;
using VetConnect.Web.Mcp;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Security;
using VetConnect.Web.Services;

var builder = WebApplication.CreateBuilder(args);

static bool IsApiOrMcpPath(PathString path) =>
    path.StartsWithSegments("/api") || path.StartsWithSegments("/mcp");

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' bulunamadı.");

// Tüm katmanların (MVC, REST API ve MCP) ortak kullanacağı SQLite veritabanı bağlamını kaydediyoruz.
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(connectionString));

// ASP.NET Core Identity altyapısını güçlü parola, Türkçe hata mesajları ve hesap kilitleme
// (brute-force koruması) kurallarıyla yapılandırıyoruz.
builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = false;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddErrorDescriber<TurkishIdentityErrorDescriber>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

// Oturum çerezlerinde XSS yoluyla çerez okunmasını engellemek için HttpOnly etkinleştirilir;
// SameSite=Lax ayarı CSRF riskini azaltır. /api/ isteklerinde HTML yönlendirme yerine
// RFC 7807 uyumlu 401/403 ProblemDetails döndürülür.
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    // Üretim ortamında oturum çerezinin yalnızca HTTPS üzerinden iletilmesini zorunlu kılıyoruz;
    // Development ortamında yerel HTTP testleri ve MCP Inspector için SameAsRequest korunur.
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.SlidingExpiration = true;

    options.Events.OnRedirectToLogin = async context =>
    {
        if (IsApiOrMcpPath(context.Request.Path))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(
                new ProblemDetails
                {
                    Status = StatusCodes.Status401Unauthorized,
                    Title = "Kimlik Doğrulaması Gerekli",
                    Detail = "Bu API veya MCP kaynağına erişmek için oturum açmanız gerekmektedir.",
                    Instance = context.Request.Path
                },
                options: null,
                contentType: "application/problem+json; charset=utf-8");
            return;
        }

        context.Response.Redirect(context.RedirectUri);
    };

    options.Events.OnRedirectToAccessDenied = async context =>
    {
        if (IsApiOrMcpPath(context.Request.Path))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(
                new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Yetki Yetersiz",
                    Detail = "Bu API veya MCP işlemini gerçekleştirme yetkiniz bulunmamaktadır.",
                    Instance = context.Request.Path
                },
                options: null,
                contentType: "application/problem+json; charset=utf-8");
            return;
        }

        context.Response.Redirect(context.RedirectUri);
    };

    // Oturum açıldıktan sonra pasifleştirilen (IsActive = false) veya silinen bir hesabın
    // mevcut çereziyle MVC veya API işlemi yapmaya devam etmesini her istekte engelliyoruz.
    options.Events.OnValidatePrincipal = async context =>
    {
        await SecurityStampValidator.ValidatePrincipalAsync(context);
        if (context.Principal is null)
        {
            return;
        }

        var userId = context.Principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            return;
        }

        var dbContext = context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
        var isActive = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => (bool?)u.IsActive)
            .SingleOrDefaultAsync(context.HttpContext.RequestAborted);

        if (isActive != true)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        }
    };
});

// Rol tabanlı yetkilendirme politikalarını tek merkezde tanımlıyoruz.
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AppPolicies.RequireAdmin, policy =>
        policy.RequireRole(AppRoles.Admin));

    options.AddPolicy(AppPolicies.RequireVeterinarian, policy =>
        policy.RequireRole(AppRoles.Veterinarian));

    options.AddPolicy(AppPolicies.RequireMember, policy =>
        policy.RequireRole(AppRoles.Member));

    options.AddPolicy(AppPolicies.RequireClinicStaff, policy =>
        policy.RequireRole(AppRoles.Admin, AppRoles.Veterinarian));
});

builder.Services.Configure<DemoAdminOptions>(
    builder.Configuration.GetSection(DemoAdminOptions.SectionName));

builder.Services.Configure<AppointmentSchedulingOptions>(
    builder.Configuration.GetSection(AppointmentSchedulingOptions.SectionName));

builder.Services.Configure<McpOptions>(
    builder.Configuration.GetSection(McpOptions.SectionName));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpContextAccessor();

// Rol değişikliği veya parola yenileme sonrası eski oturum çerezlerinin hızlıca geçersiz
// kılınması için SecurityStamp doğrulama aralığını 30 dakika varsayılanından 1 dakikaya indiriyoruz.
// (IsActive = false kontrolü ise OnValidatePrincipal içinde her istekte anlık uygulanır.)
builder.Services.Configure<SecurityStampValidatorOptions>(options =>
{
    options.ValidationInterval = TimeSpan.FromMinutes(1);
});

// Cookie tabanlı JSON API yazma isteklerinde CSRF token'ın standart bir HTTP başlığından
// (X-CSRF-TOKEN) okunmasını sağlıyoruz; MVC formları gizli form alanını kullanmaya devam eder.
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
});

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

// MCP sunucusunu yalnızca güncel Streamable HTTP transportu ve Stateless oturum moduyla
// yapılandırıyoruz. Stateless mod sayesinde her araç çağrısı kendi HTTP isteğinin
// doğrulanmış Identity kullanıcısıyla çalışır; MCP session ID asla kimlik yerine geçmez.
builder.Services
    .AddMcpServer(options =>
    {
        options.ServerInfo = new()
        {
            Name = "VetConnect",
            Version = "1.0.0"
        };
    })
    .WithHttpTransport(httpOptions =>
    {
        httpOptions.SessionMode = HttpServerSessionMode.Stateless;
    })
    .WithTools<AppointmentMcpTools>()
    .WithTools<VaccinationMcpTools>();

// Ortak uygulama servisleri: MVC, REST API ve gelecekteki MCP katmanları aynı servisleri tüketir.
builder.Services.AddScoped<IIdentitySeedService, IdentitySeedService>();
builder.Services.AddScoped<IVeterinarianAccountService, VeterinarianAccountService>();
builder.Services.AddScoped<IResourceOwnershipService, ResourceOwnershipService>();
builder.Services.AddScoped<IAppointmentService, AppointmentService>();
builder.Services.AddScoped<IVeterinarianQueryService, VeterinarianQueryService>();
builder.Services.AddScoped<IVaccinationQueryService, VaccinationQueryService>();
builder.Services.AddScoped<IReportService, ReportService>();
// Klinik, hizmet ve uzmanlık yönetimi servisleri
builder.Services.AddScoped<ClinicService>();
builder.Services.AddScoped<ServiceManagementService>();
builder.Services.AddScoped<SpecialtyManagementService>();
builder.Services.AddScoped<ClinicSeedService>();
// Veteriner yönetimi servisi
builder.Services.AddScoped<VeterinarianManagementService>();
builder.Services.AddScoped<VeterinarianAvailabilityService>();
builder.Services.AddScoped<PetManagementService>();
builder.Services.AddScoped<VaccinationManagementService>();
builder.Services.AddScoped<ExaminationManagementService>();
builder.Services.AddScoped<AdminDashboardService>();
// Tüm durum değiştiren MVC ve cookie tabanlı API isteklerinde (POST/PUT/DELETE) anti-forgery
// token kontrolünü otomatik uygulayarak CSRF açıklarını kapatıyoruz.
builder.Services.AddControllersWithViews(options =>
    {
        options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    })
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

var app = builder.Build();


using (var scope = app.Services.CreateScope())
{
    var seedService = scope.ServiceProvider
        .GetRequiredService<IIdentitySeedService>();

    await seedService.SeedAsync();

    // Başlangıç klinik kaydını ve çalışma saatlerini oluşturuyoruz.
    if (app.Configuration.GetValue<bool>("ClinicSeed:Enabled", true))
    {
        var clinicSeedService = scope.ServiceProvider
            .GetRequiredService<ClinicSeedService>();

        clinicSeedService.Seed();
    }
}


// API isteklerinde beklenmeyen sunucu hatalarının stack trace veya SQL ayrıntısı sızdırmadan
// standart 500 ProblemDetails olarak dönmesini sağlıyoruz.
app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        if (IsApiOrMcpPath(context.Request.Path))
        {
            var feature = context.Features.Get<IExceptionHandlerFeature>();
            if (feature is not null)
            {
                var logger = context.RequestServices.GetRequiredService<ILoggerFactory>()
                    .CreateLogger("VetConnect.ApiExceptionHandler");
                logger.LogError(feature.Error, "API/MCP isteğinde beklenmeyen hata oluştu: {Path}", context.Request.Path);
            }

            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await context.Response.WriteAsJsonAsync(
                new ProblemDetails
                {
                    Status = StatusCodes.Status500InternalServerError,
                    Title = "Sunucu Hatası",
                    Detail = "İstek işlenirken beklenmeyen bir hata oluştu.",
                    Instance = context.Request.Path
                },
                options: null,
                contentType: "application/problem+json; charset=utf-8");
            return;
        }

        context.Response.Redirect("/Home/Error");
    });
});

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

// MCP Streamable HTTP güvenliği: çapraz kaynaklı (DNS rebinding / CSRF) Origin isteklerini reddeder.
app.UseMiddleware<McpOriginValidationMiddleware>();

// Kimlik doğrulama middleware'i, yetkilendirme middleware'inden mutlaka önce çalışmalıdır.
app.UseAuthentication();
app.UseAuthorization();

// .NET 10 OpenAPI şeması güvenlik gereği yalnızca Development ortamında yayınlanır.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// MCP endpoint'i kimlik doğrulaması olmadan asla erişilebilir değildir.
app.MapMcp("/mcp").RequireAuthorization();

// MCP Streamable HTTP spesifikasyonu gereği Stateless sunucular, isteğe bağlı SSE dinleme
// akışını (GET /mcp) veya oturum kapatma isteğini (DELETE /mcp) sunmuyorsa 404 yerine
// 405 Method Not Allowed (Allow: POST) döndürmelidir; aksi hâlde MCP Inspector gibi
// standart uyumlu istemciler bağlantıyı hata durumuna geçirir.
app.MapMethods("/mcp", [HttpMethods.Get, HttpMethods.Delete], (HttpContext context) =>
{
    context.Response.Headers.Allow = HttpMethods.Post;
    return Results.Problem(
        title: "Yöntem Desteklenmiyor",
        detail: "VetConnect MCP sunucusu Stateless Streamable HTTP modunda çalışır; yalnızca POST /mcp desteklenir.",
        statusCode: StatusCodes.Status405MethodNotAllowed,
        instance: context.Request.Path);
}).RequireAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();

// Entegrasyon testlerinde WebApplicationFactory<Program> erişimi için gereklidir.
public partial class Program
{
}
