using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Security;
using VetConnect.Web.Services;

var builder = WebApplication.CreateBuilder(args);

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
// SameSite=Lax ayarı CSRF riskini azaltır. Giriş, çıkış ve yetkisiz erişim yolları açıkça tanımlanır.
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.SlidingExpiration = true;

    // Oturum açıldıktan sonra pasifleştirilen (IsActive = false) veya silinen bir hesabın
    // mevcut çereziyle işlem yapmaya devam etmesini her kimlik doğrulama isteğinde engelliyoruz.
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

builder.Services.AddSingleton(TimeProvider.System);

// Ortak kimlik tohumlama, veteriner hesap yönetimi, kaynak sahipliği (IDOR) ve randevu motoru servisleri.
builder.Services.AddScoped<IIdentitySeedService, IdentitySeedService>();
builder.Services.AddScoped<IVeterinarianAccountService, VeterinarianAccountService>();
builder.Services.AddScoped<IResourceOwnershipService, ResourceOwnershipService>();
builder.Services.AddScoped<IAppointmentService, AppointmentService>();

// Tüm durum değiştiren MVC isteklerinde (POST/PUT/DELETE) anti-forgery token kontrolünü
// otomatik uygulayarak unutulabilecek CSRF açıklarını baştan önlüyoruz.
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});

var app = builder.Build();

// Uygulama başlangıcında sistem rollerini ve (yalnızca açıkça etkinleştirilmiş yerel
// Development ortamında) demo yönetici hesabını idempotent şekilde hazırlıyoruz.
using (var scope = app.Services.CreateScope())
{
    var seedService = scope.ServiceProvider.GetRequiredService<IIdentitySeedService>();
    await seedService.SeedAsync();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

// Kimlik doğrulama middleware'i, yetkilendirme middleware'inden mutlaka önce çalışmalıdır.
app.UseAuthentication();
app.UseAuthorization();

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
