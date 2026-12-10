
using System.Security.Claims;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Security;
using VetConnect.Web.Services;
using VetConnect.Web.ViewModels.Veterinarian;

namespace VetConnect.Tests;

public class VeterinarianManagementTests
{
    // Testler için geçici veritabanı oluşturma.
    private ApplicationDbContext CreateContext(
        SqliteConnection connection)
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite(connection)
                .Options;

        var context = new ApplicationDbContext(options);

        context.Database.Migrate();

        ClinicSeedService seedService =
            new ClinicSeedService(context);

        seedService.Seed();

        return context;
    }

    // Test için veteriner kaydı oluşturma.
    private Veterinarian CreateVeterinarian(
        ApplicationDbContext context,
        string name,
        string licenseNumber,
        bool isActive = true)
    {
        var clinic = context.Clinics.Single();

        string email = licenseNumber + "@test.local";

        ApplicationUser user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = name,
            IsActive = true
        };

        Veterinarian veterinarian = new Veterinarian
        {
            User = user,
            ClinicId = clinic.Id,
            LicenseNumber = licenseNumber,
            IsActive = isActive
        };

        context.Veterinarians.Add(veterinarian);
        context.SaveChanges();

        return veterinarian;
    }

    // Test kullanıcısının kimlik ve rol bilgilerini oluşturma.
    private ClaimsPrincipal CreateActor(
        string role, string userId = "test-user")
    {
        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, userId),
            new Claim(ClaimTypes.Role, role)
        };

        var identity = new ClaimsIdentity(claims, "Test");

        return new ClaimsPrincipal(identity);
    }

    // Test 1: Admin veteriner bilgilerini güncelleyebilir.
    [Fact]
    public void UpdateVeterinarian_AdminCanUpdateProfile()
    {
        using var connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        connection.Open();

        using var context = CreateContext(connection);

        var veterinarian = CreateVeterinarian(
            context, "Test Veteriner", "VET-001");

        var service = new VeterinarianManagementService(
            context, new ResourceOwnershipService(context));

        var admin = CreateActor(AppRoles.Admin);

        var model = new VeterinarianEditViewModel
        {
            FullName = "Guncellenen Veteriner",
            LicenseNumber = "VET-002",
            Title = "Uzman Veteriner",
            Biography = "Test biyografi"
        };

        var result = service.UpdateVeterinarian(
            admin, veterinarian.Id, model);

        Assert.True(result.Succeeded);

        context.ChangeTracker.Clear();

        var updated = context.Veterinarians
            .Include(v => v.User)
            .Single(v => v.Id == veterinarian.Id);

        Assert.Equal(model.FullName, updated.User.FullName);
        Assert.Equal(model.LicenseNumber, updated.LicenseNumber);
        Assert.Equal(model.Title, updated.Title);
        Assert.Equal(model.Biography, updated.Biography);
    }

    // Test 2: Tekrarlanan ruhsat numarası engellenir.
    [Fact]
    public void UpdateVeterinarian_RejectsDuplicateLicense()
    {
        using var connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        connection.Open();

        using var context = CreateContext(connection);

        var first = CreateVeterinarian(
            context, "Birinci Veteriner", "VET-001");

        var second = CreateVeterinarian(
            context, "Ikinci Veteriner", "VET-002");

        var service = new VeterinarianManagementService(
            context, new ResourceOwnershipService(context));

        var admin = CreateActor(AppRoles.Admin);

        var model = new VeterinarianEditViewModel
        {
            FullName = "Ikinci Veteriner",
            LicenseNumber = first.LicenseNumber
        };

        var result = service.UpdateVeterinarian(
            admin, second.Id, model);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Conflict,
            result.StatusCode);

        context.ChangeTracker.Clear();

        var saved = context.Veterinarians
            .Single(v => v.Id == second.Id);

        Assert.Equal("VET-002", saved.LicenseNumber);
    }

    // Test 3: Veteriner yalnızca kendi profilini görebilir.
    [Fact]
    public void GetVeterinarianById_VeterinarianCanOnlyViewOwnProfile()
    {
        using var connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        connection.Open();

        using var context = CreateContext(connection);

        var first = CreateVeterinarian(
            context, "Birinci Veteriner", "VET-001");

        var second = CreateVeterinarian(
            context, "Ikinci Veteriner", "VET-002");

        var service = new VeterinarianManagementService(
            context, new ResourceOwnershipService(context));

        var actor = CreateActor(
            AppRoles.Veterinarian, first.UserId);

        var ownProfile = service.GetVeterinarianById(
            actor, first.Id);

        var otherProfile = service.GetVeterinarianById(
            actor, second.Id);

        Assert.NotNull(ownProfile);
        Assert.Equal(first.Id, ownProfile.Id);
        Assert.Null(otherProfile);

        var visibleVeterinarians =
            service.GetVeterinarians(actor);

        Assert.Single(visibleVeterinarians);
        Assert.Equal(first.Id, visibleVeterinarians[0].Id);
    }

    // Test 4: Üyeler yalnızca aktif veterinerleri
    // ruhsat numaraları olmadan görüntüleyebilir.
    [Fact]
    public void GetVeterinarians_MemberSeesOnlyActiveProfiles()
    {
        using var connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        connection.Open();

        using var context = CreateContext(connection);

        var active = CreateVeterinarian(
            context, "Aktif Veteriner", "VET-001");

        var inactive = CreateVeterinarian(
            context, "Pasif Veteriner", "VET-002", false);

        var service = new VeterinarianManagementService(
            context, new ResourceOwnershipService(context));

        var member = CreateActor(AppRoles.Member);

        var veterinarians =
            service.GetVeterinarians(member);

        var visible = Assert.Single(veterinarians);

        Assert.Equal(active.Id, visible.Id);
        Assert.True(visible.IsActive);
        Assert.Null(visible.LicenseNumber);

        var activeDetails = service.GetVeterinarianById(
            member, active.Id);

        Assert.NotNull(activeDetails);
        Assert.Null(activeDetails.LicenseNumber);

        var inactiveDetails = service.GetVeterinarianById(
            member, inactive.Id);

        Assert.Null(inactiveDetails);
    }
}
