using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Security;
using VetConnect.Web.Services;

namespace VetConnect.Tests;

// Rollerin idempotent tohumlanmasını, demo admin hesabının yalnızca Development ortamında
// etkinleştirildiğinde çalışmasını ve normal kullanıcı parola politikasının zayıflamadığını doğrular.
public sealed class IdentitySeedAndDemoAdminTests
{
    [Fact]
    public async Task SeedAsync_IsIdempotent_CreatesExactlyThreeRolesEvenWhenCalledRepeatedly()
    {
        await using var factory = new TestWebApplicationFactory("Development");
        using var scope = factory.Services.CreateScope();

        var seedService = scope.ServiceProvider.GetRequiredService<IIdentitySeedService>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

        await seedService.SeedAsync();
        await seedService.SeedAsync();

        var roles = await roleManager.Roles.Select(r => r.Name!).ToListAsync();
        Assert.Equal(3, roles.Count);
        Assert.Contains(AppRoles.Admin, roles);
        Assert.Contains(AppRoles.Veterinarian, roles);
        Assert.Contains(AppRoles.Member, roles);
    }

    [Fact]
    public async Task SeedAsync_DevelopmentWithDemoAdminEnabled_SupportsShortDemoPasswordWithoutWeakeningUserPolicy()
    {
        var demoEmail = "ogrenci-demo-test@sakarya.edu.tr";
        var extraConfig = new Dictionary<string, string?>
        {
            ["DemoAdmin:Enabled"] = "true",
            ["DemoAdmin:Email"] = demoEmail,
            ["DemoAdmin:Password"] = "sau",
            ["DemoAdmin:FullName"] = "Yerel Demo Admin"
        };

        await using var factory = new TestWebApplicationFactory("Development", extraConfig);
        using var scope = factory.Services.CreateScope();

        var seedService = scope.ServiceProvider.GetRequiredService<IIdentitySeedService>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // İkinci kez çağrıldığında mükerrer admin oluşturmamalıdır (idempotent).
        await seedService.SeedAsync();

        var matchingAdmins = await dbContext.Users.Where(u => u.Email == demoEmail).ToListAsync();
        Assert.Single(matchingAdmins);

        var adminUser = matchingAdmins[0];
        Assert.NotEqual("sau", adminUser.PasswordHash);
        Assert.True(await userManager.IsInRoleAsync(adminUser, AppRoles.Admin));
        Assert.True(await userManager.CheckPasswordAsync(adminUser, "sau"));

        // Normal kullanıcı kaydı için güçlü parola politikası bozulmamış olmalıdır.
        var normalUser = new ApplicationUser
        {
            UserName = "normal-user@vetconnect.local",
            Email = "normal-user@vetconnect.local",
            FullName = "Normal Uye"
        };

        var weakCreateResult = await userManager.CreateAsync(normalUser, "sau");
        Assert.False(weakCreateResult.Succeeded);
        Assert.Contains(weakCreateResult.Errors, e => e.Description.Contains("en az 8 karakter"));
    }

    [Fact]
    public async Task SeedAsync_ProductionWithDemoAdminEnabled_StrictlyBlocksDemoAdminCreation()
    {
        var demoEmail = "prod-blocked-demo@sakarya.edu.tr";
        var extraConfig = new Dictionary<string, string?>
        {
            ["DemoAdmin:Enabled"] = "true",
            ["DemoAdmin:Email"] = demoEmail,
            ["DemoAdmin:Password"] = "sau",
            ["DemoAdmin:FullName"] = "Engellenen Admin"
        };

        await using var factory = new TestWebApplicationFactory("Production", extraConfig);
        using var scope = factory.Services.CreateScope();

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        // Roller Production ortamında da oluşturulmalı, ancak demo admin kesinlikle oluşturulmamalıdır.
        Assert.True(await roleManager.RoleExistsAsync(AppRoles.Admin));
        Assert.True(await roleManager.RoleExistsAsync(AppRoles.Veterinarian));
        Assert.True(await roleManager.RoleExistsAsync(AppRoles.Member));

        var blockedAdmin = await userManager.FindByEmailAsync(demoEmail);
        Assert.Null(blockedAdmin);
    }
}
