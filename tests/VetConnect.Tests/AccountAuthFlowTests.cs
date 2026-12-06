using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Security;

namespace VetConnect.Tests;

// Kayıt, rol manipülasyonu koruması, giriş, hesap kilitleme, open redirect önleme,
// CSRF korumalı çıkış ve yetkisiz erişim akışlarını uçtan uca HTTP üzerinden doğrular.
public sealed class AccountAuthFlowTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;

    public AccountAuthFlowTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private HttpClient CreateNoRedirectClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        HandleCookies = true
    });

    [Fact]
    public async Task Register_ValidUserAndRoleTamperingAttempt_AssignsOnlyMemberRoleAndHashesPassword()
    {
        using var client = CreateNoRedirectClient();
        var getResp = await client.GetAsync("/Account/Register");
        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
        var token = TestWebApplicationFactory.ExtractAntiForgeryToken(await getResp.Content.ReadAsStringAsync());

        var email = $"uye_{Guid.NewGuid():N}@vetconnect.local";
        var password = "StrongPassword1";

        // İstemci tarafından bilinçli olarak Admin/Veterinarian rol alanları enjekte edilse dahi
        // sunucu bunları yok saymalı ve yalnızca Member rolünü atamalıdır.
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["FullName"] = "Zeynep Demir",
            ["Email"] = email,
            ["Password"] = password,
            ["ConfirmPassword"] = password,
            ["Role"] = AppRoles.Admin,
            ["Roles"] = AppRoles.Veterinarian
        });

        var postResp = await client.PostAsync("/Account/Register", form);
        Assert.Equal(HttpStatusCode.Redirect, postResp.StatusCode);
        Assert.Equal("/", postResp.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByEmailAsync(email);

        Assert.NotNull(user);
        Assert.Equal("Zeynep Demir", user.FullName);
        Assert.NotEqual(password, user.PasswordHash);
        Assert.False(string.IsNullOrWhiteSpace(user.PasswordHash));

        var roles = await userManager.GetRolesAsync(user);
        Assert.Single(roles);
        Assert.Equal(AppRoles.Member, roles[0]);
        Assert.DoesNotContain(AppRoles.Admin, roles);
        Assert.DoesNotContain(AppRoles.Veterinarian, roles);
    }

    [Fact]
    public async Task Register_DuplicateEmailAndWeakPassword_ReturnTurkishValidationErrors()
    {
        using var client = CreateNoRedirectClient();

        var existingEmail = $"dup_{Guid.NewGuid():N}@vetconnect.local";
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var seedRes = await userManager.CreateAsync(new ApplicationUser
            {
                UserName = existingEmail,
                Email = existingEmail,
                FullName = "Mevcut Uye"
            }, "StrongPassword1");
            Assert.True(seedRes.Succeeded);
        }

        // 1) Mükerrer e-posta denemesi Türkçe hata döndürmelidir.
        var getResp1 = await client.GetAsync("/Account/Register");
        var token1 = TestWebApplicationFactory.ExtractAntiForgeryToken(await getResp1.Content.ReadAsStringAsync());

        using (var dupForm = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token1,
            ["FullName"] = "Tekrar Kayit",
            ["Email"] = existingEmail,
            ["Password"] = "StrongPassword1",
            ["ConfirmPassword"] = "StrongPassword1"
        }))
        {
            var dupResp = await client.PostAsync("/Account/Register", dupForm);
            Assert.Equal(HttpStatusCode.OK, dupResp.StatusCode);
            var body = WebUtility.HtmlDecode(await dupResp.Content.ReadAsStringAsync());
            Assert.Contains("zaten kayıtlı", body);
        }

        // 2) Normal kullanıcı kaydında zayıf parola ("sau") Türkçe doğrulama hatasıyla reddedilmelidir.
        var getResp2 = await client.GetAsync("/Account/Register");
        var token2 = TestWebApplicationFactory.ExtractAntiForgeryToken(await getResp2.Content.ReadAsStringAsync());

        using (var weakForm = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token2,
            ["FullName"] = "Zayif Parola",
            ["Email"] = $"weak_{Guid.NewGuid():N}@vetconnect.local",
            ["Password"] = "sau",
            ["ConfirmPassword"] = "sau"
        }))
        {
            var weakResp = await client.PostAsync("/Account/Register", weakForm);
            Assert.Equal(HttpStatusCode.OK, weakResp.StatusCode);
            var body = WebUtility.HtmlDecode(await weakResp.Content.ReadAsStringAsync());
            Assert.Contains("en az 8 karakter", body);
        }
    }

    [Fact]
    public async Task Login_InvalidPasswordNonExistentEmailAndInactiveUser_ReturnSameGenericError()
    {
        var activeEmail = $"active_{Guid.NewGuid():N}@vetconnect.local";
        var inactiveEmail = $"inactive_{Guid.NewGuid():N}@vetconnect.local";

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await userManager.CreateAsync(new ApplicationUser
            {
                UserName = activeEmail,
                Email = activeEmail,
                FullName = "Aktif Uye",
                IsActive = true
            }, "StrongPassword1")).Succeeded);

            Assert.True((await userManager.CreateAsync(new ApplicationUser
            {
                UserName = inactiveEmail,
                Email = inactiveEmail,
                FullName = "Pasif Uye",
                IsActive = false
            }, "StrongPassword1")).Succeeded);
        }

        async Task<string> AttemptLoginAsync(string email, string password)
        {
            using var client = CreateNoRedirectClient();
            var getResp = await client.GetAsync("/Account/Login");
            var token = TestWebApplicationFactory.ExtractAntiForgeryToken(await getResp.Content.ReadAsStringAsync());

            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["Email"] = email,
                ["Password"] = password
            });

            var resp = await client.PostAsync("/Account/Login", form);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            return WebUtility.HtmlDecode(await resp.Content.ReadAsStringAsync());
        }

        var wrongPassHtml = await AttemptLoginAsync(activeEmail, "WrongPassword9");
        var missingUserHtml = await AttemptLoginAsync($"missing_{Guid.NewGuid():N}@vetconnect.local", "WrongPassword9");
        var inactiveUserHtml = await AttemptLoginAsync(inactiveEmail, "StrongPassword1");

        const string expectedError = "E-posta veya parola hatalı.";
        Assert.Contains(expectedError, wrongPassHtml);
        Assert.Contains(expectedError, missingUserHtml);
        Assert.Contains(expectedError, inactiveUserHtml);
    }

    [Fact]
    public async Task Login_FiveConsecutiveFailedAttempts_LocksAccountOut()
    {
        var email = $"lockout_{Guid.NewGuid():N}@vetconnect.local";

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await userManager.CreateAsync(new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Kilitleme Testi",
                IsActive = true
            }, "StrongPassword1")).Succeeded);
        }

        using var client = CreateNoRedirectClient();
        string lastBody = string.Empty;

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var getResp = await client.GetAsync("/Account/Login");
            var token = TestWebApplicationFactory.ExtractAntiForgeryToken(await getResp.Content.ReadAsStringAsync());

            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["Email"] = email,
                ["Password"] = "YanlisParola1"
            });

            var postResp = await client.PostAsync("/Account/Login", form);
            Assert.Equal(HttpStatusCode.OK, postResp.StatusCode);
            lastBody = WebUtility.HtmlDecode(await postResp.Content.ReadAsStringAsync());
        }

        Assert.Contains("geçici olarak kilitlendi", lastBody);

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync(email);
            Assert.NotNull(user);
            Assert.True(await userManager.IsLockedOutAsync(user));
        }
    }

    [Theory]
    [InlineData("https://evil.example/phish")]
    [InlineData("//evil.example/phish")]
    public async Task Login_ExternalReturnUrl_PreventsOpenRedirect(string maliciousReturnUrl)
    {
        var email = $"openredir_{Guid.NewGuid():N}@vetconnect.local";
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await userManager.CreateAsync(new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Yonlendirme Testi",
                IsActive = true
            }, "StrongPassword1")).Succeeded);
        }

        using var client = CreateNoRedirectClient();
        var getResp = await client.GetAsync($"/Account/Login?returnUrl={Uri.EscapeDataString(maliciousReturnUrl)}");
        var token = TestWebApplicationFactory.ExtractAntiForgeryToken(await getResp.Content.ReadAsStringAsync());

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Email"] = email,
            ["Password"] = "StrongPassword1",
            ["ReturnUrl"] = maliciousReturnUrl
        });

        var postResp = await client.PostAsync("/Account/Login", form);
        Assert.Equal(HttpStatusCode.Redirect, postResp.StatusCode);
        Assert.Equal("/", postResp.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Logout_RequiresCsrfProtectedPost_AndSignsOutAuthenticatedUser()
    {
        using var client = CreateNoRedirectClient();

        // Önce yeni bir kullanıcı kaydedip oturum açıyoruz.
        var regGet = await client.GetAsync("/Account/Register");
        var regToken = TestWebApplicationFactory.ExtractAntiForgeryToken(await regGet.Content.ReadAsStringAsync());
        var email = $"logout_{Guid.NewGuid():N}@vetconnect.local";

        using (var regForm = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = regToken,
            ["FullName"] = "Cikis Testi",
            ["Email"] = email,
            ["Password"] = "StrongPassword1",
            ["ConfirmPassword"] = "StrongPassword1"
        }))
        {
            var regPost = await client.PostAsync("/Account/Register", regForm);
            Assert.Equal(HttpStatusCode.Redirect, regPost.StatusCode);
        }

        // GET /Account/Logout izin verilmemelidir (CSRF önleme).
        var getLogout = await client.GetAsync("/Account/Logout");
        Assert.Equal(HttpStatusCode.NotFound, getLogout.StatusCode);

        // Anti-Forgery Token olmadan POST /Account/Logout 400 BadRequest dönmelidir.
        var postWithoutToken = await client.PostAsync("/Account/Logout", new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.BadRequest, postWithoutToken.StatusCode);

        // Ana sayfadaki çıkış formundan geçerli token alıp çıkış yapıyoruz.
        var homeResp = await client.GetAsync("/");
        var homeHtml = await homeResp.Content.ReadAsStringAsync();
        Assert.Contains("Cikis Testi", homeHtml);
        Assert.DoesNotContain(email, homeHtml);
        var logoutToken = TestWebApplicationFactory.ExtractAntiForgeryToken(homeHtml);

        using var logoutForm = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = logoutToken
        });

        var logoutResp = await client.PostAsync("/Account/Logout", logoutForm);
        Assert.Equal(HttpStatusCode.Redirect, logoutResp.StatusCode);
        Assert.Equal("/", logoutResp.Headers.Location?.OriginalString);

        var homeAfterLogout = await (await client.GetAsync("/")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("Cikis Testi", homeAfterLogout);
        Assert.DoesNotContain(email, homeAfterLogout);

        var protectedPage = await client.GetAsync("/Appointments");

        Assert.Equal(
            HttpStatusCode.Redirect,
            protectedPage.StatusCode);

        Assert.Equal(
            "/Account/Login",
            protectedPage.Headers.Location?.AbsolutePath);
    }

    [Fact]
    public async Task AccessDenied_Returns403WithTurkishMessage()
    {
        using var client = CreateNoRedirectClient();
        var response = await client.GetAsync("/Account/AccessDenied");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("Erişim Engellendi", html);
    }

    [Fact]
    public async Task DeactivatedAccount_ExistingCookieSession_IsRejectedOnNextRequest()
    {
        using var client = CreateNoRedirectClient();

        // 1) Kullanıcı kayıt olup aktif bir oturum çerezi alır.
        var regGet = await client.GetAsync("/Account/Register");
        var regToken = TestWebApplicationFactory.ExtractAntiForgeryToken(await regGet.Content.ReadAsStringAsync());
        var email = $"deactivate_{Guid.NewGuid():N}@vetconnect.local";

        using (var regForm = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = regToken,
            ["FullName"] = "Pasiflestirilecek Uye",
            ["Email"] = email,
            ["Password"] = "StrongPassword1",
            ["ConfirmPassword"] = "StrongPassword1"
        }))
        {
            var regPost = await client.PostAsync("/Account/Register", regForm);
            Assert.Equal(HttpStatusCode.Redirect, regPost.StatusCode);
        }

        // Oturum aktifken yetkili sayfaya erişilebildiğini doğruluyoruz.
        var beforeDeactivate = await client.GetAsync("/Appointments");
        Assert.Equal(HttpStatusCode.OK, beforeDeactivate.StatusCode);

        // 2) Yönetici tarafından hesap veritabanında pasifleştirilir.
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync(email);
            Assert.NotNull(user);
            user.IsActive = false;
            Assert.True((await userManager.UpdateAsync(user)).Succeeded);
        }

        // 3) Aynı çerezle yapılan bir sonraki istek OnValidatePrincipal tarafından reddedilip
        // giriş sayfasına yönlendirilmelidir.
        var afterDeactivate = await client.GetAsync("/Appointments");
        Assert.Equal(HttpStatusCode.Redirect, afterDeactivate.StatusCode);
        Assert.Equal("/Account/Login", afterDeactivate.Headers.Location?.AbsolutePath);
    }
}
