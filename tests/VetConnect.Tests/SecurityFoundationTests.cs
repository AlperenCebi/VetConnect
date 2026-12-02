using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Security;
using VetConnect.Web.Services;

namespace VetConnect.Tests;

// Merkezi rol sabitleri, politika kayıtları, servis kayıtları ve güvenli demo yapılandırması için temel testlerdir.
public sealed class SecurityFoundationTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;

    public SecurityFoundationTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void AppRoles_ContainsAllPlannedRolesWithDisplayNames()
    {
        Assert.Equal(3, AppRoles.All.Count);
        Assert.Contains(AppRoles.Admin, AppRoles.All);
        Assert.Contains(AppRoles.Veterinarian, AppRoles.All);
        Assert.Contains(AppRoles.Member, AppRoles.All);

        foreach (var role in AppRoles.All)
        {
            Assert.True(AppRoles.DisplayNames.TryGetValue(role, out var label));
            Assert.False(string.IsNullOrWhiteSpace(label));
        }
    }

    [Fact]
    public void DemoAdminOptions_DisabledByDefaultWithoutHardcodedSecrets()
    {
        using var scope = _factory.Services.CreateScope();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<DemoAdminOptions>>().Value;

        Assert.False(options.Enabled);
        Assert.True(string.IsNullOrWhiteSpace(options.Password));
    }

    [Fact]
    public async Task IdentityServicesAndAuthorizationPolicies_AreRegisteredInDiContainer()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetService<RoleManager<IdentityRole>>();
        var policyProvider = scope.ServiceProvider.GetRequiredService<IAuthorizationPolicyProvider>();

        Assert.NotNull(userManager);
        Assert.NotNull(roleManager);
        Assert.NotNull(scope.ServiceProvider.GetService<IIdentitySeedService>());
        Assert.NotNull(scope.ServiceProvider.GetService<IVeterinarianAccountService>());
        Assert.NotNull(scope.ServiceProvider.GetService<IResourceOwnershipService>());
        Assert.NotNull(scope.ServiceProvider.GetService<IAppointmentService>());
        Assert.NotNull(scope.ServiceProvider.GetService<IVeterinarianQueryService>());
        Assert.NotNull(scope.ServiceProvider.GetService<IVaccinationQueryService>());
        Assert.NotNull(scope.ServiceProvider.GetService<IReportService>());

        Assert.NotNull(await policyProvider.GetPolicyAsync(AppPolicies.RequireAdmin));
        Assert.NotNull(await policyProvider.GetPolicyAsync(AppPolicies.RequireVeterinarian));
        Assert.NotNull(await policyProvider.GetPolicyAsync(AppPolicies.RequireMember));
        Assert.NotNull(await policyProvider.GetPolicyAsync(AppPolicies.RequireClinicStaff));
    }
}
