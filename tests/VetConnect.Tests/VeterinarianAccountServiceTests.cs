using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Security;
using VetConnect.Web.Services;

namespace VetConnect.Tests;

// Veteriner hesabı oluşturma, mevcut kullanıcıyla ilişkilendirme ve pasifleştirme işlemlerinin
// yalnızca Admin yetkisiyle çalışıp işlem bütünlüğünü (transaction) koruduğunu doğrular.
public sealed class VeterinarianAccountServiceTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;

    public VeterinarianAccountServiceTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private static ClaimsPrincipal CreatePrincipal(string userId, params string[] roles)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId) };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
    }

    private async Task<Clinic> SeedClinicAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var clinic = new Clinic
        {
            Name = $"Test Klinigi {Guid.NewGuid():N}",
            Address = "Serdivan, Sakarya",
            Phone = "0264 111 22 33",
            IsActive = true
        };
        dbContext.Clinics.Add(clinic);
        await dbContext.SaveChangesAsync();
        return clinic;
    }

    [Fact]
    public async Task CreateVeterinarianAccount_ByAdmin_CreatesUserAssignsRoleAndLinksEntity()
    {
        var clinic = await SeedClinicAsync();
        var admin = CreatePrincipal("admin-1", AppRoles.Admin);
        var email = $"vet_{Guid.NewGuid():N}@vetconnect.local";
        var license = $"TR-VET-{Guid.NewGuid():N}"[..20];

        using var scope = _factory.Services.CreateScope();
        var vetService = scope.ServiceProvider.GetRequiredService<IVeterinarianAccountService>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var result = await vetService.CreateVeterinarianAccountAsync(admin, new CreateVeterinarianAccountRequest
        {
            FullName = "Dr. Ahmet Karaca",
            Email = email,
            Password = "VetPassword1",
            ClinicId = clinic.Id,
            LicenseNumber = license,
            Title = "Uzm. Vet. Hek."
        });

        Assert.True(result.Succeeded);
        Assert.NotNull(result.Data);
        Assert.Equal(clinic.Id, result.Data.ClinicId);
        Assert.Equal(license, result.Data.LicenseNumber);

        var createdUser = await userManager.FindByIdAsync(result.Data.UserId);
        Assert.NotNull(createdUser);
        Assert.True(await userManager.IsInRoleAsync(createdUser, AppRoles.Veterinarian));
    }

    [Fact]
    public async Task CreateOrLinkVeterinarian_ByNonAdminOrAnonymous_IsBlocked()
    {
        var clinic = await SeedClinicAsync();
        var member = CreatePrincipal("member-1", AppRoles.Member);
        var vet = CreatePrincipal("vet-1", AppRoles.Veterinarian);
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());

        using var scope = _factory.Services.CreateScope();
        var vetService = scope.ServiceProvider.GetRequiredService<IVeterinarianAccountService>();

        var request = new CreateVeterinarianAccountRequest
        {
            FullName = "Yetkisiz Deneme",
            Email = $"unauth_{Guid.NewGuid():N}@vetconnect.local",
            Password = "VetPassword1",
            ClinicId = clinic.Id,
            LicenseNumber = $"LIC-{Guid.NewGuid():N}"[..16]
        };

        var memberResult = await vetService.CreateVeterinarianAccountAsync(member, request);
        Assert.False(memberResult.Succeeded);
        Assert.Equal(ServiceStatusCode.Forbidden, memberResult.StatusCode);

        var vetResult = await vetService.CreateVeterinarianAccountAsync(vet, request);
        Assert.False(vetResult.Succeeded);
        Assert.Equal(ServiceStatusCode.Forbidden, vetResult.StatusCode);

        var anonResult = await vetService.CreateVeterinarianAccountAsync(anonymous, request);
        Assert.False(anonResult.Succeeded);
        Assert.Equal(ServiceStatusCode.Unauthorized, anonResult.StatusCode);

        var linkByMember = await vetService.LinkExistingUserAsVeterinarianAsync(member, new LinkVeterinarianAccountRequest
        {
            UserId = "member-1",
            ClinicId = clinic.Id,
            LicenseNumber = "LIC-BLOCKED"
        });
        Assert.False(linkByMember.Succeeded);
        Assert.Equal(ServiceStatusCode.Forbidden, linkByMember.StatusCode);
    }

    [Fact]
    public async Task LinkExistingUserAndDeactivate_ByAdmin_ManagesRoleAndPreservesRecord()
    {
        var clinic = await SeedClinicAsync();
        var admin = CreatePrincipal("admin-2", AppRoles.Admin);
        var email = $"existing_{Guid.NewGuid():N}@vetconnect.local";

        string userId;
        using (var seedScope = _factory.Services.CreateScope())
        {
            var userManager = seedScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Dr. Elif Arslan",
                IsActive = true
            };
            Assert.True((await userManager.CreateAsync(user, "StrongPassword1")).Succeeded);
            userId = user.Id;
        }

        using var scope = _factory.Services.CreateScope();
        var vetService = scope.ServiceProvider.GetRequiredService<IVeterinarianAccountService>();
        var userManager2 = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var linkResult = await vetService.LinkExistingUserAsVeterinarianAsync(admin, new LinkVeterinarianAccountRequest
        {
            UserId = userId,
            ClinicId = clinic.Id,
            LicenseNumber = $"LNK-{Guid.NewGuid():N}"[..16],
            Title = "Vet. Hek."
        });

        Assert.True(linkResult.Succeeded);
        Assert.NotNull(linkResult.Data);

        var linkedUser = await userManager2.FindByIdAsync(userId);
        Assert.NotNull(linkedUser);
        Assert.True(await userManager2.IsInRoleAsync(linkedUser, AppRoles.Veterinarian));

        // Pasifleştirme kaydı fiziksel olarak silmeden IsActive=false yapmalı ve Veteriner rolünü kaldırmalıdır.
        var deactivateResult = await vetService.DeactivateVeterinarianAccountAsync(admin, linkResult.Data.Id);
        Assert.True(deactivateResult.Succeeded);

        var persistedVet = await dbContext.Veterinarians.AsNoTracking().SingleAsync(v => v.Id == linkResult.Data.Id);
        Assert.False(persistedVet.IsActive);
        Assert.False(await userManager2.IsInRoleAsync(linkedUser, AppRoles.Veterinarian));
    }

    [Fact]
    public async Task CreateVeterinarianAccount_DuplicateLicense_ReturnsConflictWithoutOrphanUser()
    {
        var clinic = await SeedClinicAsync();
        var admin = CreatePrincipal("admin-3", AppRoles.Admin);
        var sharedLicense = $"DUP-{Guid.NewGuid():N}"[..16];

        using var scope = _factory.Services.CreateScope();
        var vetService = scope.ServiceProvider.GetRequiredService<IVeterinarianAccountService>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var first = await vetService.CreateVeterinarianAccountAsync(admin, new CreateVeterinarianAccountRequest
        {
            FullName = "Ilk Hekim",
            Email = $"first_{Guid.NewGuid():N}@vetconnect.local",
            Password = "VetPassword1",
            ClinicId = clinic.Id,
            LicenseNumber = sharedLicense
        });
        Assert.True(first.Succeeded);

        var secondEmail = $"second_{Guid.NewGuid():N}@vetconnect.local";
        var second = await vetService.CreateVeterinarianAccountAsync(admin, new CreateVeterinarianAccountRequest
        {
            FullName = "Ikinci Hekim",
            Email = secondEmail,
            Password = "VetPassword1",
            ClinicId = clinic.Id,
            LicenseNumber = sharedLicense
        });

        Assert.False(second.Succeeded);
        Assert.Equal(ServiceStatusCode.Conflict, second.StatusCode);
        Assert.Null(await userManager.FindByEmailAsync(secondEmail));
    }
}
