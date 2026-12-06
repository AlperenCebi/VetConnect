using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Security;
using VetConnect.Web.Services;

namespace VetConnect.Tests;

// Kayıt -> Giriş -> REST API müsaitlik -> MVC randevu oluşturma -> REST API okuma ->
// MCP yeniden müsaitlik sorgusu -> Çakışma reddi -> Veteriner onayı -> Yetkisiz erişim engeli ->
// Pasif hesap oturum reddi adımlarının tamamını tek izole SQLite veritabanı üzerinde doğrular.
public sealed class EndToEndCrossLayerIntegrationTests : IAsyncLifetime
{
    private TestWebApplicationFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new TestWebApplicationFactory();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task FullCrossLayerWorkflow_FromRegistrationToApprovalIsolationAndDeactivation_SucceedsEndToEnd()
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var password = "CrossLayer123!";
        var memberAEmail = $"e2e-member-a-{suffix}@vetconnect.local";
        var memberBEmail = $"e2e-member-b-{suffix}@vetconnect.local";
        var vetEmail = $"e2e-vet-{suffix}@vetconnect.local";
        var futureMonday = GetNextMonday();
        var mondayText = futureMonday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // 1) Kullanıcı kaydı: Gerçek /Account/Register akışıyla Üye A ve Üye B hesaplarını oluşturuyoruz.
        using var memberAClient = CreateCookieClient();
        await RegisterMemberAsync(memberAClient, "E2E Uye A", memberAEmail, password);

        using var memberBClient = CreateCookieClient();
        await RegisterMemberAsync(memberBClient, "E2E Uye B", memberBEmail, password);

        // 2) Kimlik doğrulama: Üye A POST çıkış yapıp gerçek /Account/Login ekranından tekrar giriş yapar.
        await LogoutAsync(memberAClient);
        await SignInAsync(memberAClient, memberAEmail, password);

        // Geliştirici B'nin henüz eklemediği klinik/hizmet/veteriner/hayvan verilerini test bağlamında hazırlıyoruz.
        var (serviceId, vetId, petAId, petBId, petAName) = await SeedClinicAndPetsAsync(
            memberAEmail, memberBEmail, vetEmail, password, suffix);

        // 3) Uygun veteriner ve saat sorgulama (REST API): aktif veteriner ve 09:00 boş slotu görünmelidir.
        var vetsResp = await memberAClient.GetAsync($"/api/veterinarians?serviceId={serviceId}");
        Assert.Equal(HttpStatusCode.OK, vetsResp.StatusCode);
        var vetsJson = await vetsResp.Content.ReadAsStringAsync();
        Assert.Contains("Dr. E2E Hekim", vetsJson);

        var availResp = await memberAClient.GetAsync(
            $"/api/appointments/availability?serviceId={serviceId}&date={mondayText}&veterinarianId={vetId}");
        Assert.Equal(HttpStatusCode.OK, availResp.StatusCode);
        var availJson = await availResp.Content.ReadAsStringAsync();
        Assert.Contains("09:00", availJson);

        // 4) MVC üzerinden randevu oluşturma (POST /Appointments/Create + Anti-Forgery Token).
        var createGet = await memberAClient.GetAsync("/Appointments/Create");
        Assert.Equal(HttpStatusCode.OK, createGet.StatusCode);
        var createToken = TestWebApplicationFactory.ExtractAntiForgeryToken(await createGet.Content.ReadAsStringAsync());

        int createdAppointmentId;
        using (var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = createToken,
            ["PetId"] = petAId.ToString(CultureInfo.InvariantCulture),
            ["ServiceId"] = serviceId.ToString(CultureInfo.InvariantCulture),
            ["VeterinarianId"] = vetId.ToString(CultureInfo.InvariantCulture),
            ["Date"] = mondayText,
            ["StartTimeLocal"] = "09:00",
            ["OwnerNotes"] = "E2E MVC randevusu"
        }))
        {
            var createPost = await memberAClient.PostAsync("/Appointments/Create", form);
            Assert.Equal(HttpStatusCode.Redirect, createPost.StatusCode);
            var location = createPost.Headers.Location?.ToString() ?? string.Empty;
            var idSegment = location.Split('/', StringSplitOptions.RemoveEmptyEntries).Last();
            createdAppointmentId = int.Parse(idSegment, CultureInfo.InvariantCulture);
        }

        // 5) REST API üzerinden ilgili kaydı görüntüleme (GET /api/appointments/{id}).
        var apiGetResp = await memberAClient.GetAsync($"/api/appointments/{createdAppointmentId}");
        Assert.Equal(HttpStatusCode.OK, apiGetResp.StatusCode);
        using (var doc = JsonDocument.Parse(await apiGetResp.Content.ReadAsStringAsync()))
        {
            Assert.Equal(createdAppointmentId, doc.RootElement.GetProperty("id").GetInt32());
            Assert.Equal("Pending", doc.RootElement.GetProperty("status").GetString());
            Assert.Equal(petAName, doc.RootElement.GetProperty("petName").GetString());
            Assert.Equal(30, doc.RootElement.GetProperty("serviceDurationMinutesSnapshot").GetInt32());
            Assert.Equal(600.00m, doc.RootElement.GetProperty("servicePriceSnapshot").GetDecimal());
        }

        // 6) MCP üzerinden uygun saatleri yeniden sorgulama: 09:00 ve 09:15 (30 dk çakışması) artık boş olmamalı,
        // 09:30 ise ardışık slot olarak uygun görünmelidir.
        await using var mcpMemberA = await CreateAuthenticatedMcpClientAsync(memberAClient);
        var mcpSlots = await mcpMemberA.CallToolAsync("uygun_saatler", new Dictionary<string, object?>
        {
            ["hizmetId"] = serviceId,
            ["tarih"] = mondayText,
            ["veterinerId"] = vetId
        });
        Assert.NotEqual(true, mcpSlots.IsError);
        var mcpSlotsText = ExtractText(mcpSlots);
        Assert.DoesNotContain("\"baslangicSaati\": \"09:00\"", mcpSlotsText);
        Assert.DoesNotContain("\"baslangicSaati\": \"09:15\"", mcpSlotsText);
        Assert.Contains("\"baslangicSaati\": \"09:30\"", mcpSlotsText);

        // 7) Çakışan randevu talebinin reddedilmesi (hem MCP üzerinden hem REST API üzerinden 409 Conflict).
        var mcpConflict = await mcpMemberA.CallToolAsync("randevu_olustur", new Dictionary<string, object?>
        {
            ["hayvanId"] = petAId,
            ["hizmetId"] = serviceId,
            ["veterinerId"] = vetId,
            ["baslangicZamani"] = $"{mondayText}T09:15"
        });
        Assert.True(mcpConflict.IsError);
        Assert.Contains("Conflict", ExtractText(mcpConflict));

        var csrfB = await FetchCsrfTokenAsync(memberBClient);
        var conflictUtc = AppointmentService.ConvertClinicLocalToUtc(
            futureMonday,
            new TimeOnly(9, 0),
            AppointmentService.ResolveClinicTimeZone("Europe/Istanbul"));

        using (var apiConflictMsg = new HttpRequestMessage(HttpMethod.Post, "/api/appointments")
        {
            Content = JsonContent.Create(new
            {
                petId = petBId,
                veterinarianId = vetId,
                serviceId,
                startTimeUtc = conflictUtc
            })
        })
        {
            apiConflictMsg.Headers.Add("X-CSRF-TOKEN", csrfB);
            var apiConflictResp = await memberBClient.SendAsync(apiConflictMsg);
            Assert.Equal(HttpStatusCode.Conflict, apiConflictResp.StatusCode);
        }

        // 8) İlgili veteriner tarafından randevu onayı (POST /Appointments/Approve/{id}) ve durum doğrulaması.
        using var vetClient = CreateCookieClient();
        await SignInAsync(vetClient, vetEmail, password);

        var vetDetails = await vetClient.GetAsync($"/Appointments/Details/{createdAppointmentId}");
        Assert.Equal(HttpStatusCode.OK, vetDetails.StatusCode);
        var approveToken = TestWebApplicationFactory.ExtractAntiForgeryToken(await vetDetails.Content.ReadAsStringAsync());

        using (var approveForm = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = approveToken
        }))
        {
            var approvePost = await vetClient.PostAsync($"/Appointments/Approve/{createdAppointmentId}", approveForm);
            Assert.Equal(HttpStatusCode.Redirect, approvePost.StatusCode);
        }

        var approvedApiResp = await memberAClient.GetAsync($"/api/appointments/{createdAppointmentId}");
        Assert.Equal(HttpStatusCode.OK, approvedApiResp.StatusCode);
        using (var approvedDoc = JsonDocument.Parse(await approvedApiResp.Content.ReadAsStringAsync()))
        {
            Assert.Equal("Approved", approvedDoc.RootElement.GetProperty("status").GetString());
        }

        // 9) Yetkisiz kullanıcı (Üye B) erişiminin MVC, REST API ve MCP katmanlarının tamamında engellenmesi.
        var unauthMvc = await memberBClient.GetAsync($"/Appointments/Details/{createdAppointmentId}");
        Assert.Equal(HttpStatusCode.Redirect, unauthMvc.StatusCode);
        Assert.Contains("/Account/AccessDenied", unauthMvc.Headers.Location?.ToString());

        var unauthApi = await memberBClient.GetAsync($"/api/appointments/{createdAppointmentId}");
        Assert.Equal(HttpStatusCode.Forbidden, unauthApi.StatusCode);

        await using var mcpMemberB = await CreateAuthenticatedMcpClientAsync(memberBClient);
        var unauthMcpVacc = await mcpMemberB.CallToolAsync("asi_takvimi", new Dictionary<string, object?>
        {
            ["hayvanAdi"] = petAName
        });
        Assert.True(unauthMcpVacc.IsError);
        Assert.Contains("NotFound", ExtractText(unauthMcpVacc));

        var unauthMcpCreate = await mcpMemberB.CallToolAsync("randevu_olustur", new Dictionary<string, object?>
        {
            ["hayvanId"] = petAId,
            ["hizmetId"] = serviceId,
            ["veterinerId"] = vetId,
            ["baslangicZamani"] = $"{mondayText}T11:00"
        });
        Assert.True(unauthMcpCreate.IsError);
        Assert.Contains("Forbidden", ExtractText(unauthMcpCreate));

        // 10) Pasif hesabın (IsActive = false) mevcut çereziyle sonraki MVC, REST API ve MCP isteklerinin reddedilmesi.
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var userA = await userManager.FindByEmailAsync(memberAEmail);
            Assert.NotNull(userA);
            userA.IsActive = false;
            Assert.True((await userManager.UpdateAsync(userA)).Succeeded);
        }

        var deactivatedMvc = await memberAClient.GetAsync("/Appointments");
        Assert.Equal(HttpStatusCode.Redirect, deactivatedMvc.StatusCode);
        Assert.Contains("/Account/Login", deactivatedMvc.Headers.Location?.ToString());

        var deactivatedApi = await memberAClient.GetAsync("/api/appointments");
        Assert.Equal(HttpStatusCode.Unauthorized, deactivatedApi.StatusCode);

        var deactivatedMcp = await memberAClient.PostAsJsonAsync(
            "/mcp",
            new { jsonrpc = "2.0", id = 77, method = "tools/list" });
        Assert.Equal(HttpStatusCode.Unauthorized, deactivatedMcp.StatusCode);
    }

    private HttpClient CreateCookieClient()
    {
        return _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });
    }

    private static Task<McpClient> CreateAuthenticatedMcpClientAsync(HttpClient authenticatedHttpClient)
    {
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(authenticatedHttpClient.BaseAddress!, "/mcp"),
                TransportMode = HttpTransportMode.StreamableHttp
            },
            authenticatedHttpClient,
            ownsHttpClient: false);

        return McpClient.CreateAsync(transport);
    }

    private async Task<(int ServiceId, int VetId, int PetAId, int PetBId, string PetAName)> SeedClinicAndPetsAsync(
        string memberAEmail,
        string memberBEmail,
        string vetEmail,
        string password,
        string suffix)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var memberA = await userManager.FindByEmailAsync(memberAEmail);
        var memberB = await userManager.FindByEmailAsync(memberBEmail);
        Assert.NotNull(memberA);
        Assert.NotNull(memberB);

        var vetUser = new ApplicationUser
        {
            UserName = vetEmail,
            Email = vetEmail,
            FullName = "Dr. E2E Hekim",
            IsActive = true
        };
        Assert.True((await userManager.CreateAsync(vetUser, password)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(vetUser, AppRoles.Veterinarian)).Succeeded);

        var clinic = new Clinic
        {
            Name = $"E2E Klinik {suffix}",
            Address = "Serdivan, Sakarya",
            Phone = "0264 500 00 00",
            TimeZoneId = "Europe/Istanbul",
            IsActive = true
        };

        var workingHour = new ClinicWorkingHour
        {
            Clinic = clinic,
            DayOfWeek = DayOfWeek.Monday,
            OpenTime = new TimeOnly(9, 0),
            CloseTime = new TimeOnly(17, 0),
            IsClosed = false
        };

        var service = new Service
        {
            Clinic = clinic,
            Name = $"E2E Muayene {suffix}",
            DurationMinutes = 30,
            Price = 600.00m,
            IsActive = true
        };

        var vet = new Veterinarian
        {
            User = vetUser,
            Clinic = clinic,
            LicenseNumber = $"E2E-LIC-{suffix}",
            Title = "Vet. Hek.",
            IsActive = true
        };

        var petAName = $"PatiA_{suffix}";
        var petA = new Pet { OwnerId = memberA.Id, Name = petAName, Species = "Kedi", IsActive = true };
        var petB = new Pet { OwnerId = memberB.Id, Name = $"PatiB_{suffix}", Species = "Kopek", IsActive = true };

        db.AddRange(
            clinic, workingHour, service, vet,
            new VeterinarianService { Veterinarian = vet, Service = service },
            new VeterinarianAvailability
            {
                Veterinarian = vet,
                DayOfWeek = DayOfWeek.Monday,
                StartTime = new TimeOnly(9, 0),
                EndTime = new TimeOnly(17, 0),
                IsAvailable = true
            },
            petA, petB);

        await db.SaveChangesAsync();
        return (service.Id, vet.Id, petA.Id, petB.Id, petAName);
    }

    private static async Task RegisterMemberAsync(HttpClient client, string fullName, string email, string password)
    {
        var getReg = await client.GetAsync("/Account/Register");
        Assert.Equal(HttpStatusCode.OK, getReg.StatusCode);
        var token = TestWebApplicationFactory.ExtractAntiForgeryToken(await getReg.Content.ReadAsStringAsync());

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["FullName"] = fullName,
            ["Email"] = email,
            ["Password"] = password,
            ["ConfirmPassword"] = password
        });

        var postReg = await client.PostAsync("/Account/Register", form);
        Assert.Equal(HttpStatusCode.Redirect, postReg.StatusCode);
    }

    private static async Task LogoutAsync(HttpClient client)
    {
        var home = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, home.StatusCode);
        var token = TestWebApplicationFactory.ExtractAntiForgeryToken(await home.Content.ReadAsStringAsync());

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token
        });

        var postLogout = await client.PostAsync("/Account/Logout", form);
        Assert.Equal(HttpStatusCode.Redirect, postLogout.StatusCode);
    }

    private static async Task SignInAsync(HttpClient client, string email, string password)
    {
        var getLogin = await client.GetAsync("/Account/Login");
        Assert.Equal(HttpStatusCode.OK, getLogin.StatusCode);
        var token = TestWebApplicationFactory.ExtractAntiForgeryToken(await getLogin.Content.ReadAsStringAsync());

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Email"] = email,
            ["Password"] = password
        });

        var resp = await client.PostAsync("/Account/Login", form);
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
    }

    private static async Task<string> FetchCsrfTokenAsync(HttpClient client)
    {
        var tokenResp = await client.GetAsync("/api/antiforgery/token");
        Assert.Equal(HttpStatusCode.OK, tokenResp.StatusCode);
        using var doc = JsonDocument.Parse(await tokenResp.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("token").GetString()!;
    }

    private static string ExtractText(CallToolResult result)
    {
        return string.Join("\n", result.Content.OfType<TextContentBlock>().Select(b => b.Text));
    }

    private static DateOnly GetNextMonday()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2));
        var daysUntilMonday = ((int)DayOfWeek.Monday - (int)today.DayOfWeek + 7) % 7;
        return today.AddDays(daysUntilMonday == 0 ? 7 : daysUntilMonday);
    }
}
