using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Security;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' bulunamadı.");

// Tüm katmanların (MVC, REST API ve MCP) ortak kullanacağı SQLite veritabanı bağlamını kaydediyoruz.
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(connectionString));

// ASP.NET Core Identity altyapısını güvenli parola ve hesap kilitleme (brute-force koruması)
// varsayılanlarıyla kuruyoruz. Üyelik akışları bir sonraki görevde tamamlanacaktır.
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
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

// Oturum çerezlerinde XSS yoluyla çerez okunmasını engellemek için HttpOnly etkinleştirilir;
// SameSite=Lax ayarı ise CSRF saldırı yüzeyini azaltır.
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.SlidingExpiration = true;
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

// Tüm durum değiştiren MVC isteklerinde (POST/PUT/DELETE) anti-forgery token kontrolünü
// otomatik uygulayarak unutulabilecek CSRF açıklarını baştan önlüyoruz.
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});

var app = builder.Build();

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
