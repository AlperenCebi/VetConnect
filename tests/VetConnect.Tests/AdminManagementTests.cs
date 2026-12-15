using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Security;
using VetConnect.Web.Services;

namespace VetConnect.Tests;

public class AdminManagementTests : IDisposable
{
    // Her test gerçek kullanıcı veritabanından bağımsız çalışır.
    private readonly TestWebApplicationFactory _factory = new();

    private readonly string _password =
        $"TestAa1{Guid.NewGuid():N}";

    private static readonly string[] AdminPages =
    [
        "/Admin/Index",
        "/Admin/Reports",
        "/Admin/Users"
    ];

    private async Task<ApplicationUser> CreateUserAsync(
        string name,
        string role,
        bool isActive = true)
    {
        using var scope = _factory.Services.CreateScope();

        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

        var email = $"{Guid.NewGuid():N}@test.local";

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = name,
            IsActive = isActive
        };

        var createResult = await userManager
            .CreateAsync(user, _password);

        Assert.True(createResult.Succeeded);

        var roleResult = await userManager
            .AddToRoleAsync(user, role);

        Assert.True(roleResult.Succeeded);

        return user;
    }

    private static ClaimsPrincipal CreateActor(
        ApplicationUser user,
        string role)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Role, role)
        };

        return new ClaimsPrincipal(
            new ClaimsIdentity(claims, "Test"));
    }

    [Fact]
    public async Task Dashboard_ReturnsCorrectStatistics()
    {
        var admin = await CreateUserAsync(
            "Test Admin", AppRoles.Admin);

        var member = await CreateUserAsync(
            "Test Member", AppRoles.Member);

        var vetUser = await CreateUserAsync(
            "Test Veterinarian", AppRoles.Veterinarian);

        var inactiveVetUser = await CreateUserAsync(
            "Inactive Veterinarian",
            AppRoles.Veterinarian,
            false);

        using var scope = _factory.Services.CreateScope();

        var context = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var dashboardService = scope.ServiceProvider
            .GetRequiredService<AdminDashboardService>();

        var clinic = new Clinic
        {
            Name = "Test Klinik",
            Address = "Test Adres",
            Phone = "02645550000",
            TimeZoneId = "Europe/Istanbul",
            IsActive = true
        };

        var veterinarian = new Veterinarian
        {
            Clinic = clinic,
            UserId = vetUser.Id,
            LicenseNumber = "TEST-VET-001",
            IsActive = true
        };

        var inactiveVeterinarian = new Veterinarian
        {
            Clinic = clinic,
            UserId = inactiveVetUser.Id,
            LicenseNumber = "TEST-VET-002",
            IsActive = true
        };

        var pet = new Pet
        {
            OwnerId = member.Id,
            Name = "Boncuk",
            Species = "Kedi",
            IsActive = true
        };

        var inactivePet = new Pet
        {
            OwnerId = member.Id,
            Name = "Pamuk",
            Species = "Kedi",
            IsActive = false
        };

        var service = new Service
        {
            Clinic = clinic,
            Name = "Test Muayene",
            DurationMinutes = 30,
            Price = 600m,
            IsActive = true
        };

        var inactiveService = new Service
        {
            Clinic = clinic,
            Name = "Test Pasif Hizmet",
            DurationMinutes = 30,
            Price = 300m,
            IsActive = false
        };

        context.AddRange(
            clinic,
            veterinarian,
            inactiveVeterinarian,
            pet,
            inactivePet,
            service,
            inactiveService);

        await context.SaveChangesAsync();

        var start = DateTime.UtcNow.AddDays(-1);

        var completedAppointment = new Appointment
        {
            PetId = pet.Id,
            VeterinarianId = veterinarian.Id,
            ServiceId = service.Id,

            StartTimeUtc = start,
            EndTimeUtc = start.AddMinutes(30),

            ServiceDurationMinutesSnapshot = 30,
            ServicePriceSnapshot = 500.50m,

            Status = AppointmentStatus.Completed
        };

        var pendingAppointment = new Appointment
        {
            PetId = pet.Id,
            VeterinarianId = veterinarian.Id,
            ServiceId = service.Id,

            StartTimeUtc = start.AddDays(2),
            EndTimeUtc = start.AddDays(2).AddMinutes(30),

            ServiceDurationMinutesSnapshot = 30,
            ServicePriceSnapshot = 600m,

            Status = AppointmentStatus.Pending
        };

        context.Appointments.AddRange(
            completedAppointment,
            pendingAppointment);

        await context.SaveChangesAsync();

        var actor = CreateActor(admin, AppRoles.Admin);

        var result = await dashboardService
            .GetDashboardAsync(actor);

        Assert.True(result.Succeeded);
        Assert.NotNull(result.Data);

        Assert.Equal(1, result.Data.ActiveVeterinarianCount);
        Assert.Equal(1, result.Data.ActivePetCount);
        Assert.Equal(1, result.Data.ActiveServiceCount);

        Assert.Equal(2, result.Data.TotalAppointmentCount);
        Assert.Equal(1, result.Data.PendingAppointmentCount);
        Assert.Equal(1, result.Data.CompletedAppointmentCount);

        // Güncel hizmet fiyatı değil, tamamlanan randevunun
        // oluşturulduğu sırada kaydedilen ücreti kullanılmalıdır.
        Assert.Equal(
            500.50m,
            result.Data.CompletedServicesFeeTotal);
    }

    [Fact]
    public async Task Users_ReturnCorrectRolesAndAccountStatus()
    {
        var admin = await CreateUserAsync(
            "Test Admin", AppRoles.Admin);

        await CreateUserAsync(
            "Test Member", AppRoles.Member);

        await CreateUserAsync(
            "Test Veterinarian", AppRoles.Veterinarian);

        await CreateUserAsync(
            "Inactive Member", AppRoles.Member, false);

        using var scope = _factory.Services.CreateScope();

        var dashboardService = scope.ServiceProvider
            .GetRequiredService<AdminDashboardService>();

        var result = await dashboardService.GetUsersAsync(
            CreateActor(admin, AppRoles.Admin));

        Assert.True(result.Succeeded);
        Assert.NotNull(result.Data);

        var users = result.Data;

        Assert.Equal(4, users.Count);
        Assert.Equal(3, users.Count(u => u.IsActive));
        Assert.Equal(1, users.Count(u => !u.IsActive));

        Assert.Contains(users, u =>
            u.FullName == "Test Admin" &&
            u.Roles.Contains(AppRoles.Admin) &&
            u.IsActive);

        Assert.Contains(users, u =>
            u.FullName == "Test Member" &&
            u.Roles.Contains(AppRoles.Member) &&
            u.IsActive);

        Assert.Contains(users, u =>
            u.FullName == "Test Veterinarian" &&
            u.Roles.Contains(AppRoles.Veterinarian) &&
            u.IsActive);

        Assert.Contains(users, u =>
            u.FullName == "Inactive Member" &&
            u.Roles.Contains(AppRoles.Member) &&
            !u.IsActive);
    }

    [Fact]
    public async Task AdminServices_RejectUnauthorizedActors()
    {
        var member = await CreateUserAsync(
            "Test Member", AppRoles.Member);

        var veterinarian = await CreateUserAsync(
            "Test Veterinarian", AppRoles.Veterinarian);

        var inactiveAdmin = await CreateUserAsync(
            "Inactive Admin", AppRoles.Admin, false);

        using var scope = _factory.Services.CreateScope();

        var dashboardService = scope.ServiceProvider
            .GetRequiredService<AdminDashboardService>();

        var actors = new[]
        {
            (
                Actor: new ClaimsPrincipal(
                    new ClaimsIdentity()),

                Expected: ServiceStatusCode.Unauthorized
            ),
            (
                Actor: CreateActor(member, AppRoles.Member),

                Expected: ServiceStatusCode.Forbidden
            ),
            (
                Actor: CreateActor(
                    veterinarian, AppRoles.Veterinarian),

                Expected: ServiceStatusCode.Forbidden
            ),
            (
                Actor: CreateActor(
                    inactiveAdmin, AppRoles.Admin),

                Expected: ServiceStatusCode.Unauthorized
            )
        };

        foreach (var item in actors)
        {
            var dashboardResult = await dashboardService
                .GetDashboardAsync(item.Actor);

            Assert.False(dashboardResult.Succeeded);
            Assert.Equal(
                item.Expected, dashboardResult.StatusCode);

            var usersResult = await dashboardService
                .GetUsersAsync(item.Actor);

            Assert.False(usersResult.Succeeded);
            Assert.Equal(
                item.Expected, usersResult.StatusCode);
        }
    }

    private async Task LoginAsync(
        HttpClient client,
        ApplicationUser user)
    {
        var response = await client.GetAsync("/Account/Login");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var html = await response.Content.ReadAsStringAsync();

        var token = TestWebApplicationFactory
            .ExtractAntiForgeryToken(html);

        using var form = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["Email"] = user.Email!,
                ["Password"] = _password
            });

        var loginResponse = await client.PostAsync(
            "/Account/Login", form);

        Assert.Equal(
            HttpStatusCode.Redirect,
            loginResponse.StatusCode);
    }

    // Menü gizleme dışında gerçek HTTP erişimlerinin
    // sunucu tarafından engellendiğini de doğruluyoruz.
    [Theory]
    [InlineData(AppRoles.Admin)]
    [InlineData(AppRoles.Member)]
    [InlineData(AppRoles.Veterinarian)]
    [InlineData(null)]
    public async Task AdminPages_RespectRoleAuthorization(
        string? role)
    {
        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = true
            });

        if (role is not null)
        {
            var user = await CreateUserAsync(
                "Authorization Test", role);

            await LoginAsync(client, user);
        }

        foreach (var page in AdminPages)
        {
            var response = await client.GetAsync(page);

            if (role == AppRoles.Admin)
            {
                Assert.Equal(
                    HttpStatusCode.OK,
                    response.StatusCode);
            }
            else if (role is null)
            {
                Assert.Equal(
                    HttpStatusCode.Redirect,
                    response.StatusCode);

                Assert.Equal(
                    "/Account/Login",
                    response.Headers.Location?.AbsolutePath);
            }
            else
            {
                Assert.Equal(
                    HttpStatusCode.Redirect,
                    response.StatusCode);

                Assert.Equal(
                    "/Account/AccessDenied",
                    response.Headers.Location?.AbsolutePath);
            }
        }
    }

    public void Dispose()
    {
        _factory.Dispose();
    }
}