
using System.ComponentModel.DataAnnotations;
using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Security;
using VetConnect.Web.Services;

namespace VetConnect.Tests;

public class SpecialtyManagementTests
{
    private async Task<int> CreateTestData(
        TestWebApplicationFactory factory)
    {
        using var scope = factory.Services.CreateScope();

        var context = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

        ApplicationUser user = new ApplicationUser
        {
            UserName = "vet@test.local",
            Email = "vet@test.local",
            FullName = "Test Veteriner",
            IsActive = true
        };

        var result = await userManager.CreateAsync(
            user, "StrongPassword1");

        Assert.True(result.Succeeded);

        var roleResult = await userManager.AddToRoleAsync(
            user, AppRoles.Veterinarian);

        Assert.True(roleResult.Succeeded);

        Clinic clinic = new Clinic
        {
            Name = "Test Kliniği",
            Address = "Sakarya",
            Phone = "0264 000 00 00",
            IsActive = true
        };

        Veterinarian veterinarian = new Veterinarian
        {
            UserId = user.Id,
            Clinic = clinic,
            LicenseNumber = "TEST-VET-001",
            IsActive = true
        };

        Specialty specialty = new Specialty
        {
            Name = "Cerrahi",
            Description = "Cerrahi operasyonlar"
        };

        VeterinarianSpecialty relation =
            new VeterinarianSpecialty
            {
                Veterinarian = veterinarian,
                Specialty = specialty
            };

        context.AddRange(
            clinic, veterinarian, specialty, relation);

        context.SaveChanges();

        return specialty.Id;
    }

    [Fact]
    public async Task DeleteSpecialty_RejectsAssignedSpecialty()
    {
        using var factory = new TestWebApplicationFactory();

        int specialtyId = await CreateTestData(factory);

        using var scope = factory.Services.CreateScope();

        var context = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        SpecialtyManagementService service =
            new SpecialtyManagementService(context);

        Assert.Throws<ValidationException>(() =>
        {
            service.DeleteSpecialty(specialtyId);
        });

        context.ChangeTracker.Clear();

        Assert.True(context.Specialties.Any(
            s => s.Id == specialtyId));

        Assert.True(context.VeterinarianSpecialties.Any(
            vs => vs.SpecialtyId == specialtyId));
    }

    [Fact]
    public async Task Veterinarian_CanReadButCannotManageSpecialties()
    {
        using var factory = new TestWebApplicationFactory();

        int specialtyId = await CreateTestData(factory);

        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = true
            });

        var loginPage = await client.GetAsync(
            "/Account/Login");

        string token =
            TestWebApplicationFactory.ExtractAntiForgeryToken(
                await loginPage.Content.ReadAsStringAsync());

        using var loginForm = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["Email"] = "vet@test.local",
                ["Password"] = "StrongPassword1",
                ["__RequestVerificationToken"] = token
            });

        var loginResponse = await client.PostAsync(
            "/Account/Login", loginForm);

        Assert.Equal(
            HttpStatusCode.Redirect,
            loginResponse.StatusCode);

        // Listeleme ve detay görüntüleme

        var indexResponse = await client.GetAsync(
            "/Specialty");

        Assert.Equal(
            HttpStatusCode.OK, indexResponse.StatusCode);

        string html = await indexResponse.Content
            .ReadAsStringAsync();

        Assert.Contains("Cerrahi", html);

        var detailsResponse = await client.GetAsync(
            $"/Specialty/Details/{specialtyId}");

        Assert.Equal(
            HttpStatusCode.OK, detailsResponse.StatusCode);

        // Yönetim ekranlarına erişim

        string[] addresses =
        {
            "/Specialty/Create",
            $"/Specialty/Edit/{specialtyId}",
            $"/Specialty/Delete/{specialtyId}"
        };

        string csrfToken =
            TestWebApplicationFactory.ExtractAntiForgeryToken(
                html);

        foreach (string address in addresses)
        {
            var getResponse = await client.GetAsync(address);

            Assert.Equal(
                HttpStatusCode.Redirect,
                getResponse.StatusCode);

            Assert.Equal(
                "/Account/AccessDenied",
                getResponse.Headers.Location?.AbsolutePath);

            using var form = new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = csrfToken,
                    ["Name"] = "Yetkisiz Uzmanlık"
                });

            var postResponse = await client.PostAsync(
                address, form);

            Assert.Equal(
                HttpStatusCode.Redirect,
                postResponse.StatusCode);

            Assert.Equal(
                "/Account/AccessDenied",
                postResponse.Headers.Location?.AbsolutePath);
        }
    }
}
