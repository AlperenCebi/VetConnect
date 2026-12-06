using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Security;

namespace VetConnect.Tests;

// Gerçek ModelContextProtocol.Client (McpClient + HttpClientTransport) kullanarak
// Streamable HTTP /mcp endpoint'i üzerinden protokol el sıkışmasını, araç keşfini,
// üç zorunlu aracı, kimlik doğrulama/IDOR/Origin güvenliğini, pasif hesap engelini
// ve MVC / REST API ile ortak çakışma kurallarını doğrular.
public sealed class McpServerIntegrationTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;

    public McpServerIntegrationTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private HttpClient CreateCookieClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        HandleCookies = true
    });

    private async Task<McpClient> CreateAuthenticatedMcpClientAsync(HttpClient authenticatedHttpClient)
    {
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(authenticatedHttpClient.BaseAddress!, "/mcp"),
                Name = "VetConnectTestClient"
            },
            authenticatedHttpClient,
            ownsHttpClient: false);

        return await McpClient.CreateAsync(transport);
    }

    private sealed record SeededMcpScenario(
        string MemberAEmail,
        string MemberBEmail,
        string Password,
        int ExamServiceId,
        int Vet1Id,
        int PetAUniqueId,
        int PetADup1Id,
        int PetADup2Id,
        int PetBId,
        DateOnly FutureMonday);

    private async Task<SeededMcpScenario> SeedScenarioAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var memberAEmail = $"mcp_ma_{suffix}@vetconnect.local";
        var memberBEmail = $"mcp_mb_{suffix}@vetconnect.local";
        var vetEmail = $"mcp_v1_{suffix}@vetconnect.local";
        const string password = "StrongPassword1";

        var futureMonday = GetNextMonday();
        var clinicTz = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, clinicTz));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        async Task<ApplicationUser> CreateUserAsync(string email, string fullName, string role)
        {
            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = fullName,
                IsActive = true
            };
            Assert.True((await userManager.CreateAsync(user, password)).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(user, role)).Succeeded);
            return user;
        }

        var memberA = await CreateUserAsync(memberAEmail, "MCP Uye A", AppRoles.Member);
        var memberB = await CreateUserAsync(memberBEmail, "MCP Uye B", AppRoles.Member);
        var vetUser = await CreateUserAsync(vetEmail, "Dr. Deniz Kaya", AppRoles.Veterinarian);

        var clinic = new Clinic
        {
            Name = $"MCP Klinik {suffix}",
            Address = "Serdivan, Sakarya",
            Phone = "0264 444 00 00",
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

        var examService = new Service
        {
            Clinic = clinic,
            Name = $"MCP Muayene {suffix}",
            DurationMinutes = 30,
            Price = 680.00m,
            IsActive = true
        };

        var vet = new Veterinarian
        {
            User = vetUser,
            Clinic = clinic,
            LicenseNumber = $"MCP-LIC-{suffix}",
            Title = "Uzm. Vet. Hek.",
            IsActive = true
        };

        db.AddRange(
            clinic, workingHour, examService, vet,
            new VeterinarianService { Veterinarian = vet, Service = examService },
            new VeterinarianAvailability
            {
                Veterinarian = vet,
                DayOfWeek = DayOfWeek.Monday,
                StartTime = new TimeOnly(9, 0),
                EndTime = new TimeOnly(17, 0),
                IsAvailable = true
            });

        var petAUnique = new Pet { Owner = memberA, Name = $"Boncuk_{suffix}", Species = "Kedi", Breed = "Tekir", IsActive = true };
        var petADup1 = new Pet { Owner = memberA, Name = $"Pamuk_{suffix}", Species = "Kedi", Breed = "Van", IsActive = true };
        var petADup2 = new Pet { Owner = memberA, Name = $"Pamuk_{suffix}", Species = "Kopek", Breed = "Golden", IsActive = true };
        var petB = new Pet { Owner = memberB, Name = $"GizliPati_{suffix}", Species = "Kopek", IsActive = true };

        db.AddRange(petAUnique, petADup1, petADup2, petB);

        db.VaccinationRecords.AddRange(
            new VaccinationRecord
            {
                Pet = petAUnique,
                Veterinarian = vet,
                VaccineName = "Kuduz Asisi",
                AdministeredDate = today.AddDays(-180),
                NextDueDate = today.AddDays(12)
            },
            new VaccinationRecord
            {
                Pet = petAUnique,
                Veterinarian = vet,
                VaccineName = "Karma Asi",
                AdministeredDate = today.AddDays(-40),
                NextDueDate = today.AddDays(120)
            },
            new VaccinationRecord
            {
                Pet = petADup2,
                Veterinarian = vet,
                VaccineName = "Ic Parazit",
                AdministeredDate = today.AddDays(-20),
                NextDueDate = today.AddDays(15)
            },
            new VaccinationRecord
            {
                Pet = petB,
                Veterinarian = vet,
                VaccineName = "Baska Uyenin Gizli Asisi",
                AdministeredDate = today.AddDays(-10),
                NextDueDate = today.AddDays(5)
            });

        await db.SaveChangesAsync();

        return new SeededMcpScenario(
            memberAEmail, memberBEmail, password,
            examService.Id, vet.Id,
            petAUnique.Id, petADup1.Id, petADup2.Id, petB.Id,
            futureMonday);
    }

    [Fact]
    public async Task McpEndpoint_BlocksAnonymousWith401AndUntrustedOriginWith403()
    {
        using var anonClient = CreateCookieClient();

        // 1) Kimlik doğrulamasız MCP isteği HTML Login yönlendirmesi değil, 401 ProblemDetails dönmelidir.
        using var initBody = JsonContent.Create(new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "initialize",
            @params = new { protocolVersion = "2025-03-26", capabilities = new { }, clientInfo = new { name = "anon", version = "1.0" } }
        });
        var anonResp = await anonClient.PostAsync("/mcp", initBody);
        Assert.Equal(HttpStatusCode.Unauthorized, anonResp.StatusCode);
        Assert.Contains("problem+json", anonResp.Content.Headers.ContentType?.MediaType);

        // 2) Güvenilmeyen çapraz kaynak (Origin) başlığı 403 Forbidden ile reddedilmelidir.
        using var evilOriginMsg = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 2, method = "tools/list" })
        };
        evilOriginMsg.Headers.Add("Origin", "https://evil.example");
        var evilResp = await anonClient.SendAsync(evilOriginMsg);
        Assert.Equal(HttpStatusCode.Forbidden, evilResp.StatusCode);
        Assert.Contains("problem+json", evilResp.Content.Headers.ContentType?.MediaType);

        // 3) Kimlik doğrulamasız GET /mcp ve DELETE /mcp istekleri de 401 dönmelidir.
        var anonGet = await anonClient.GetAsync("/mcp");
        Assert.Equal(HttpStatusCode.Unauthorized, anonGet.StatusCode);
        var anonDelete = await anonClient.DeleteAsync("/mcp");
        Assert.Equal(HttpStatusCode.Unauthorized, anonDelete.StatusCode);

        // 4) Oturumlu kullanıcı için Stateless Streamable HTTP gereği GET/DELETE /mcp -> 405 (Allow: POST).
        var ctx = await SeedScenarioAsync();
        using var authedClient = CreateCookieClient();
        await SignInAsync(authedClient, ctx.MemberAEmail, ctx.Password);

        var authedGet = await authedClient.GetAsync("/mcp");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, authedGet.StatusCode);
        Assert.Contains("POST", authedGet.Content.Headers.Allow);
        Assert.Contains("problem+json", authedGet.Content.Headers.ContentType?.MediaType);

        var authedDelete = await authedClient.DeleteAsync("/mcp");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, authedDelete.StatusCode);
        Assert.Contains("POST", authedDelete.Content.Headers.Allow);
    }

    [Fact]
    public async Task McpEndpoint_BlocksDnsRebindingHostAndNullOriginWith403()
    {
        var ctx = await SeedScenarioAsync();
        using var authedClient = CreateCookieClient();
        await SignInAsync(authedClient, ctx.MemberAEmail, ctx.Password);

        // 1) DNS rebinding saldırısı simülasyonu: saldırgan alan adı 127.0.0.1'e yönlendirilip
        // Host == Origin (same-origin) gönderse bile izinli olmayan Host 403 ile engellenmelidir.
        using (var rebindMsg = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 10, method = "tools/list" })
        })
        {
            rebindMsg.Headers.Host = "attacker.evil:5279";
            rebindMsg.Headers.Add("Origin", "http://attacker.evil:5279");
            var rebindResp = await authedClient.SendAsync(rebindMsg);
            Assert.Equal(HttpStatusCode.Forbidden, rebindResp.StatusCode);
            Assert.Contains("problem+json", rebindResp.Content.Headers.ContentType?.MediaType);
        }

        // 2) Origin başlığı olmasa bile güvenilmeyen Host başlığı 403 ile reddedilmelidir.
        using (var badHostOnly = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 11, method = "tools/list" })
        })
        {
            badHostOnly.Headers.Host = "rebind.invalid";
            var badHostResp = await authedClient.SendAsync(badHostOnly);
            Assert.Equal(HttpStatusCode.Forbidden, badHostResp.StatusCode);
        }

        // 3) Korumalı iframe / dosya kökenli 'Origin: null' başlığı da 403 ile reddedilmelidir.
        using (var nullOriginMsg = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 12, method = "tools/list" })
        })
        {
            nullOriginMsg.Headers.Add("Origin", "null");
            var nullOriginResp = await authedClient.SendAsync(nullOriginMsg);
            Assert.Equal(HttpStatusCode.Forbidden, nullOriginResp.StatusCode);
        }
    }

    [Fact]
    public async Task McpProtocol_DiscoverySlotsVaccinationIsolationAndAmbiguityHandling()
    {
        var ctx = await SeedScenarioAsync();
        using var httpClient = CreateCookieClient();
        await SignInAsync(httpClient, ctx.MemberAEmail, ctx.Password);

        await using var mcpClient = await CreateAuthenticatedMcpClientAsync(httpClient);

        // 1) Tool Discovery: Üç zorunlu araç ve doğru annotation ipuçları keşfedilmelidir.
        var tools = await mcpClient.ListToolsAsync();
        var toolNames = tools.Select(t => t.Name).ToHashSet();

        Assert.Contains("uygun_saatler", toolNames);
        Assert.Contains("asi_takvimi", toolNames);
        Assert.Contains("randevu_olustur", toolNames);

        var createTool = tools.Single(t => t.Name == "randevu_olustur");
        Assert.False(createTool.ProtocolTool.Annotations?.ReadOnlyHint ?? true);

        var slotsTool = tools.Single(t => t.Name == "uygun_saatler");
        Assert.True(slotsTool.ProtocolTool.Annotations?.ReadOnlyHint ?? false);

        // 2) uygun_saatler: Geçerli sorgu boş saatleri ve hizmet süresini döndürür.
        var slotsCall = await mcpClient.CallToolAsync("uygun_saatler", new Dictionary<string, object?>
        {
            ["hizmetId"] = ctx.ExamServiceId,
            ["tarih"] = ctx.FutureMonday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["veterinerId"] = ctx.Vet1Id
        });
        Assert.NotEqual(true, slotsCall.IsError);
        var slotsText = ExtractText(slotsCall);
        Assert.Contains("Dr. Deniz Kaya", slotsText);
        Assert.Contains("09:00", slotsText);
        Assert.Contains("\"hizmetSuresiDakika\": 30", slotsText);

        // 3) uygun_saatler: Geçmiş tarih ve geçersiz hizmet reddedilmelidir.
        var pastDateCall = await mcpClient.CallToolAsync("uygun_saatler", new Dictionary<string, object?>
        {
            ["hizmetId"] = ctx.ExamServiceId,
            ["tarih"] = "2020-01-01"
        });
        Assert.True(pastDateCall.IsError);

        var badServiceCall = await mcpClient.CallToolAsync("uygun_saatler", new Dictionary<string, object?>
        {
            ["hizmetId"] = 0,
            ["tarih"] = ctx.FutureMonday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        });
        Assert.True(badServiceCall.IsError);

        // 4) asi_takvimi: Kendi benzersiz hayvanının aşı geçmişi ve yaklaşan aşıları döner.
        var suffix = ctx.MemberAEmail.Split('_')[2].Split('@')[0];
        var ownVacCall = await mcpClient.CallToolAsync("asi_takvimi", new Dictionary<string, object?>
        {
            ["hayvanAdi"] = $"Boncuk_{suffix}",
            ["yaklasanGunSayisi"] = 30
        });
        Assert.NotEqual(true, ownVacCall.IsError);
        var ownVacText = ExtractText(ownVacCall);
        Assert.Contains("Kuduz Asisi", ownVacText);
        Assert.Contains("Karma Asi", ownVacText);
        Assert.Contains("Yaklaşıyor", ownVacText);

        // 5) asi_takvimi: Başka üyenin hayvan adını veya ID'sini tahmin etme girişimi reddedilmelidir.
        var otherByName = await mcpClient.CallToolAsync("asi_takvimi", new Dictionary<string, object?>
        {
            ["hayvanAdi"] = $"GizliPati_{suffix}"
        });
        Assert.True(otherByName.IsError);
        Assert.DoesNotContain("Baska Uyenin Gizli Asisi", ExtractText(otherByName));

        var otherById = await mcpClient.CallToolAsync("asi_takvimi", new Dictionary<string, object?>
        {
            ["hayvanId"] = ctx.PetBId
        });
        Assert.True(otherById.IsError);
        Assert.DoesNotContain("Baska Uyenin Gizli Asisi", ExtractText(otherById));

        // 6) asi_takvimi: Aynı isimde iki yetkili hayvan (Pamuk) bulunduğunda otomatik seçim yapılmamalı,
        // MultipleMatches dönüp hayvanId ile sorgulandığında kesin kayıt dönmelidir.
        var dupNameCall = await mcpClient.CallToolAsync("asi_takvimi", new Dictionary<string, object?>
        {
            ["hayvanAdi"] = $"Pamuk_{suffix}"
        });
        Assert.True(dupNameCall.IsError);
        var dupText = ExtractText(dupNameCall);
        Assert.Contains("MultipleMatches", dupText);
        Assert.Contains(ctx.PetADup1Id.ToString(CultureInfo.InvariantCulture), dupText);
        Assert.Contains(ctx.PetADup2Id.ToString(CultureInfo.InvariantCulture), dupText);

        var disambiguatedCall = await mcpClient.CallToolAsync("asi_takvimi", new Dictionary<string, object?>
        {
            ["hayvanId"] = ctx.PetADup2Id
        });
        Assert.NotEqual(true, disambiguatedCall.IsError);
        Assert.Contains("Ic Parazit", ExtractText(disambiguatedCall));
    }

    [Fact]
    public async Task McpAppointmentCreation_EnforcesOwnershipConflictNoDuplicateAndSharedMvcApiRules()
    {
        var ctx = await SeedScenarioAsync();
        var mondayText = ctx.FutureMonday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var clinicTz = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

        using var memberAClient = CreateCookieClient();
        await SignInAsync(memberAClient, ctx.MemberAEmail, ctx.Password);
        await using var mcpA = await CreateAuthenticatedMcpClientAsync(memberAClient);

        // 1) Başarılı MCP randevu oluşturma (sahte userId/ucret/durum parametreleri gönderilse bile yok sayılır).
        var createCall = await mcpA.CallToolAsync("randevu_olustur", new Dictionary<string, object?>
        {
            ["hayvanId"] = ctx.PetAUniqueId,
            ["hizmetId"] = ctx.ExamServiceId,
            ["veterinerId"] = ctx.Vet1Id,
            ["baslangicZamani"] = $"{mondayText}T09:00",
            ["notlar"] = "MCP asistan kaydi",
            ["userId"] = "fake-admin-id",
            ["ucret"] = 1,
            ["durum"] = "Approved"
        });
        Assert.NotEqual(true, createCall.IsError);

        using var createdJson = JsonDocument.Parse(ExtractText(createCall));
        var randevuId = createdJson.RootElement.GetProperty("randevuId").GetInt32();
        Assert.Equal("Pending", createdJson.RootElement.GetProperty("durum").GetString());
        Assert.Equal(680.00m, createdJson.RootElement.GetProperty("ucret").GetDecimal());
        Assert.Equal(30, createdJson.RootElement.GetProperty("sureDakika").GetInt32());

        // Oluşturulan randevu hem SQLite veritabanında hem MVC /Appointments/Details/{id} ekranında görünmelidir.
        var mvcDetailsResp = await memberAClient.GetAsync($"/Appointments/Details/{randevuId}");
        Assert.Equal(HttpStatusCode.OK, mvcDetailsResp.StatusCode);
        var mvcHtml = WebUtility.HtmlDecode(await mvcDetailsResp.Content.ReadAsStringAsync());
        Assert.Contains("Onay Bekliyor", mvcHtml);
        Assert.Contains("MCP asistan kaydi", mvcHtml);

        // 2) Aynı çağrının tekrarlanması çift rezervasyon oluşturmamalıdır!
        var duplicateCall = await mcpA.CallToolAsync("randevu_olustur", new Dictionary<string, object?>
        {
            ["hayvanId"] = ctx.PetAUniqueId,
            ["hizmetId"] = ctx.ExamServiceId,
            ["veterinerId"] = ctx.Vet1Id,
            ["baslangicZamani"] = $"{mondayText}T09:00"
        });
        Assert.True(duplicateCall.IsError);
        Assert.Contains("Conflict", ExtractText(duplicateCall));

        // 3) Başka üyenin hayvanıyla randevu oluşturma girişimi engellenmelidir.
        var unauthorizedPetCall = await mcpA.CallToolAsync("randevu_olustur", new Dictionary<string, object?>
        {
            ["hayvanId"] = ctx.PetBId,
            ["hizmetId"] = ctx.ExamServiceId,
            ["veterinerId"] = ctx.Vet1Id,
            ["baslangicZamani"] = $"{mondayText}T11:00"
        });
        Assert.True(unauthorizedPetCall.IsError);
        Assert.Contains("Forbidden", ExtractText(unauthorizedPetCall));

        // 4) MCP -> REST API ortak çakışma kuralı: Üye B aynı 09:00 saati için REST API'den istek atarsa 409 Conflict alır!
        using var memberBClient = CreateCookieClient();
        await SignInAsync(memberBClient, ctx.MemberBEmail, ctx.Password);
        var csrfB = await FetchCsrfTokenAsync(memberBClient);
        var slot0900Utc = TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(ctx.FutureMonday.ToDateTime(new TimeOnly(9, 0)), DateTimeKind.Unspecified),
            clinicTz);

        using (var apiConflictMsg = new HttpRequestMessage(HttpMethod.Post, "/api/appointments")
        {
            Content = JsonContent.Create(new
            {
                petId = ctx.PetBId,
                veterinarianId = ctx.Vet1Id,
                serviceId = ctx.ExamServiceId,
                startTimeUtc = slot0900Utc
            })
        })
        {
            apiConflictMsg.Headers.Add("X-CSRF-TOKEN", csrfB);
            var apiConflictResp = await memberBClient.SendAsync(apiConflictMsg);
            Assert.Equal(HttpStatusCode.Conflict, apiConflictResp.StatusCode);
        }

        // 5) MVC -> MCP ortak çakışma kuralı: Üye B MVC üzerinden 10:00'a randevu alır;
        // ardından Üye A MCP'den aynı 10:00 saatini istediğinde çakışma hatası alır!
        var mvcGet = await memberBClient.GetAsync("/Appointments/Create");
        var mvcToken = TestWebApplicationFactory.ExtractAntiForgeryToken(await mvcGet.Content.ReadAsStringAsync());
        using (var mvcForm = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = mvcToken,
            ["PetId"] = ctx.PetBId.ToString(CultureInfo.InvariantCulture),
            ["ServiceId"] = ctx.ExamServiceId.ToString(CultureInfo.InvariantCulture),
            ["VeterinarianId"] = ctx.Vet1Id.ToString(CultureInfo.InvariantCulture),
            ["Date"] = mondayText,
            ["StartTimeLocal"] = "10:00"
        }))
        {
            var mvcPost = await memberBClient.PostAsync("/Appointments/Create", mvcForm);
            Assert.Equal(HttpStatusCode.Redirect, mvcPost.StatusCode);
        }

        var mcpConflictFromMvc = await mcpA.CallToolAsync("randevu_olustur", new Dictionary<string, object?>
        {
            ["hayvanId"] = ctx.PetAUniqueId,
            ["hizmetId"] = ctx.ExamServiceId,
            ["veterinerId"] = ctx.Vet1Id,
            ["baslangicZamani"] = $"{mondayText}T10:00"
        });
        Assert.True(mcpConflictFromMvc.IsError);
        Assert.Contains("Conflict", ExtractText(mcpConflictFromMvc));
    }

    [Fact]
    public async Task DeactivatedUser_SubsequentMcpToolCall_IsRejectedWith401()
    {
        var ctx = await SeedScenarioAsync();
        using var httpClient = CreateCookieClient();
        await SignInAsync(httpClient, ctx.MemberAEmail, ctx.Password);

        await using var mcpClient = await CreateAuthenticatedMcpClientAsync(httpClient);

        // Aktifken araç çağrısı başarılı olur.
        var okCall = await mcpClient.CallToolAsync("uygun_saatler", new Dictionary<string, object?>
        {
            ["hizmetId"] = ctx.ExamServiceId,
            ["tarih"] = ctx.FutureMonday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        });
        Assert.NotEqual(true, okCall.IsError);

        // Hesap pasifleştirilir; stateless HTTP modunda bir sonraki MCP çağrısı anında 401 ile engellenir.
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync(ctx.MemberAEmail);
            Assert.NotNull(user);
            user.IsActive = false;
            Assert.True((await userManager.UpdateAsync(user)).Succeeded);
        }

        await Assert.ThrowsAnyAsync<Exception>(() =>
            mcpClient.CallToolAsync("uygun_saatler", new Dictionary<string, object?>
            {
                ["hizmetId"] = ctx.ExamServiceId,
                ["tarih"] = ctx.FutureMonday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            }).AsTask());

        // Doğrudan HTTP isteğiyle de 401 döndüğünü kesinleştiriyoruz.
        var rawResp = await httpClient.PostAsJsonAsync("/mcp", new { jsonrpc = "2.0", id = 99, method = "tools/list" });
        Assert.Equal(HttpStatusCode.Unauthorized, rawResp.StatusCode);
    }

    private static string ExtractText(CallToolResult result)
    {
        return string.Join(
            "\n",
            result.Content.OfType<TextContentBlock>().Select(b => b.Text));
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

    private static DateOnly GetNextMonday()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2));
        var daysUntilMonday = ((int)DayOfWeek.Monday - (int)today.DayOfWeek + 7) % 7;
        return today.AddDays(daysUntilMonday == 0 ? 7 : daysUntilMonday);
    }
}
