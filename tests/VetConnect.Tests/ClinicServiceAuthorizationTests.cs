
using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Security;

namespace VetConnect.Tests;

public class ClinicServiceAuthorizationTests
{
    private HttpClient CreateClient(
        TestWebApplicationFactory factory)
    {
        return factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = true
            });
    }

    private async Task Login(
        TestWebApplicationFactory factory,
        HttpClient client,
        string role)
    {
        string email = $"{role}@test.local";
        string password = "StrongPassword1";

        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider
                .GetRequiredService<UserManager<ApplicationUser>>();

            ApplicationUser user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Test Kullanıcı",
                IsActive = true
            };

            var result = await userManager.CreateAsync(
                user, password);

            Assert.True(result.Succeeded);

            var roleResult = await userManager.AddToRoleAsync(
                user, role);

            Assert.True(roleResult.Succeeded);
        }

        var loginPage = await client.GetAsync("/Account/Login");

        string token =
            TestWebApplicationFactory.ExtractAntiForgeryToken(
                await loginPage.Content.ReadAsStringAsync());

        using var form = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["Email"] = email,
                ["Password"] = password,
                ["__RequestVerificationToken"] = token
            });

        var response = await client.PostAsync(
            "/Account/Login", form);

        Assert.Equal(
            HttpStatusCode.Redirect, response.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ManagementPost_RejectsUnauthorizedUser(
        bool isMember)
    {
        using var factory = new TestWebApplicationFactory();
        using var client = CreateClient(factory);

        if (isMember)
        {
            await Login(factory, client, AppRoles.Member);
        }

        var page = await client.GetAsync(
            isMember ? "/" : "/Account/Login");

        string token =
            TestWebApplicationFactory.ExtractAntiForgeryToken(
                await page.Content.ReadAsStringAsync());

        string[] addresses =
        {
            "/Clinic/Edit",
            "/Clinic/WorkingHours",
            "/Service/Create",
            "/Service/Edit/1",
            "/Service/Delete/1",
            "/Service/Activate/1"
        };

        foreach (string address in addresses)
        {
            using var form = new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token
                });

            var response = await client.PostAsync(
                address, form);

            Assert.Equal(
                HttpStatusCode.Redirect, response.StatusCode);

            Assert.Equal(
                isMember
                    ? "/Account/AccessDenied"
                    : "/Account/Login",
                response.Headers.Location?.AbsolutePath);
        }
    }

    [Fact]
    public async Task ManagementPost_RejectsMissingCsrfToken()
    {
        using var factory = new TestWebApplicationFactory();
        using var client = CreateClient(factory);

        await Login(factory, client, AppRoles.Admin);

        string[] addresses =
        {
            "/Clinic/Edit",
            "/Clinic/WorkingHours",
            "/Service/Create",
            "/Service/Edit/1",
            "/Service/Delete/1",
            "/Service/Activate/1"
        };

        foreach (string address in addresses)
        {
            using var form = new FormUrlEncodedContent(
                new Dictionary<string, string>());

            var response = await client.PostAsync(
                address, form);

            Assert.Equal(
                HttpStatusCode.BadRequest,
                response.StatusCode);
        }
    }
}
