using System.Net;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace VetConnect.Tests;

// MVC uygulamasının temiz biçimde ayağa kalktığını, ana sayfanın HTTP 200 döndüğünü
// ve güvenli çerez ayarlarının etkin olduğunu doğrulayan smoke testlerdir.
public sealed class WebSmokeTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;

    public WebSmokeTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task HomeIndex_ReturnsSuccessAndVetConnectBranding()
    {
        using var client = _factory.CreateClient();
        var response = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);

        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("VetConnect", html);
    }

    [Fact]
    public void ApplicationCookie_UsesSecureDefaultsAndExplicitAccountPaths()
    {
        var cookieMonitor = _factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>();
        var options = cookieMonitor.Get(IdentityConstants.ApplicationScheme);

        Assert.True(options.Cookie.HttpOnly);
        Assert.Equal(SameSiteMode.Lax, options.Cookie.SameSite);
        Assert.Equal("/Account/Login", options.LoginPath);
        Assert.Equal("/Account/Logout", options.LogoutPath);
        Assert.Equal("/Account/AccessDenied", options.AccessDeniedPath);
    }
}
