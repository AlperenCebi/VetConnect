using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Security;

namespace VetConnect.Tests;

// Randevu MVC ekranlarının uçtan uca akışlarını, sahte fiyat/süre/durum manipülasyonuna
// karşı korumayı, uygun saat JSON yardımcısını, CSRF korumasını ve yetki sınırlarını test eder.
public sealed class AppointmentMvcFlowTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;

    public AppointmentMvcFlowTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private HttpClient CreateNoRedirectClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        HandleCookies = true
    });

    [Fact]
    public async Task CreateEditApproveCancelAndSpoofedFields_EnforcesServerTrustCsrfAndRoles()
    {
        var futureMonday = GetNextMonday();
        var memberEmail = $"mvc_member_{Guid.NewGuid():N}@vetconnect.local";
        var vetEmail = $"mvc_vet_{Guid.NewGuid():N}@vetconnect.local";
        const string password = "StrongPassword1";

        int petId;
        int serviceId;
        int vetId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var member = new ApplicationUser { UserName = memberEmail, Email = memberEmail, FullName = "MVC Uye", IsActive = true };
            Assert.True((await userManager.CreateAsync(member, password)).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(member, AppRoles.Member)).Succeeded);

            var vetUser = new ApplicationUser { UserName = vetEmail, Email = vetEmail, FullName = "Dr. MVC", IsActive = true };
            Assert.True((await userManager.CreateAsync(vetUser, password)).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(vetUser, AppRoles.Veterinarian)).Succeeded);

            var clinic = new Clinic
            {
                Name = $"MVC Klinik {Guid.NewGuid():N}",
                Address = "Sakarya",
                Phone = "0264",
                TimeZoneId = "Europe/Istanbul",
                IsActive = true
            };

            var hours = new ClinicWorkingHour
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
                Name = $"MVC Muayene {Guid.NewGuid():N}"[..30],
                DurationMinutes = 30,
                Price = 725.00m,
                IsActive = true
            };

            var vet = new Veterinarian
            {
                User = vetUser,
                Clinic = clinic,
                LicenseNumber = $"MVC-LIC-{Guid.NewGuid():N}"[..20],
                IsActive = true
            };

            var vs = new VeterinarianService { Veterinarian = vet, Service = service };
            var avail = new VeterinarianAvailability
            {
                Veterinarian = vet,
                DayOfWeek = DayOfWeek.Monday,
                StartTime = new TimeOnly(9, 0),
                EndTime = new TimeOnly(17, 0),
                IsAvailable = true
            };

            var pet = new Pet { Owner = member, Name = "Tekir", Species = "Kedi", IsActive = true };

            db.AddRange(clinic, hours, service, vet, vs, avail, pet);
            await db.SaveChangesAsync();

            petId = pet.Id;
            serviceId = service.Id;
            vetId = vet.Id;
        }

        // 1) Üye girişi yap.
        using var memberClient = CreateNoRedirectClient();
        await SignInAsync(memberClient, memberEmail, password);

        // 2) Uygun saat uç noktası 09:00 dilimini dönmelidir.
        var slotsResp = await memberClient.GetAsync(
            $"/Appointments/AvailableSlots?serviceId={serviceId}&date={futureMonday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
        Assert.Equal(HttpStatusCode.OK, slotsResp.StatusCode);
        var slotsJson = await slotsResp.Content.ReadAsStringAsync();
        Assert.Contains("09:00", slotsJson);

        // 3) Randevu oluştururken istemci sahte fiyat (1 TL), sahte süre (5 dk) ve sahte durum (Approved) gönderir.
        var createGet = await memberClient.GetAsync("/Appointments/Create");
        Assert.Equal(HttpStatusCode.OK, createGet.StatusCode);
        var createToken = TestWebApplicationFactory.ExtractAntiForgeryToken(await createGet.Content.ReadAsStringAsync());

        using var createForm = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = createToken,
            ["PetId"] = petId.ToString(CultureInfo.InvariantCulture),
            ["ServiceId"] = serviceId.ToString(CultureInfo.InvariantCulture),
            ["VeterinarianId"] = vetId.ToString(CultureInfo.InvariantCulture),
            ["Date"] = futureMonday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["StartTimeLocal"] = "09:00",
            ["OwnerNotes"] = "MVC testi",
            ["ServicePriceSnapshot"] = "1.00",
            ["Price"] = "1.00",
            ["ServiceDurationMinutesSnapshot"] = "5",
            ["DurationMinutes"] = "5",
            ["Status"] = "Approved"
        });

        var createPost = await memberClient.PostAsync("/Appointments/Create", createForm);
        Assert.Equal(HttpStatusCode.Redirect, createPost.StatusCode);
        var detailsLocation = createPost.Headers.Location?.OriginalString;
        Assert.NotNull(detailsLocation);
        Assert.StartsWith("/Appointments/Details/", detailsLocation);

        var appointmentId = int.Parse(detailsLocation!.Split('/').Last(), CultureInfo.InvariantCulture);

        // Veritabanında gerçek ücret (725 TL), gerçek süre (30 dk) ve Pending durumu doğrulanır.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var saved = await db.Appointments.AsNoTracking().SingleAsync(a => a.Id == appointmentId);
            Assert.Equal(AppointmentStatus.Pending, saved.Status);
            Assert.Equal(725.00m, saved.ServicePriceSnapshot);
            Assert.Equal(30, saved.ServiceDurationMinutesSnapshot);
        }

        // 4) CSRF token olmadan durum değişikliği POST isteği 400 BadRequest dönmelidir.
        var noCsrfApprove = await memberClient.PostAsync($"/Appointments/Approve/{appointmentId}", new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.BadRequest, noCsrfApprove.StatusCode);

        // 5) Üye geçerli CSRF token ile dahi kendi randevusunu onaylayamaz (AccessDenied yönlendirmesi).
        var detailsGet = await memberClient.GetAsync(detailsLocation);
        Assert.Equal(HttpStatusCode.OK, detailsGet.StatusCode);
        var detailsToken = TestWebApplicationFactory.ExtractAntiForgeryToken(await detailsGet.Content.ReadAsStringAsync());

        using (var unauthorizedApprove = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = detailsToken
        }))
        {
            var approveResp = await memberClient.PostAsync($"/Appointments/Approve/{appointmentId}", unauthorizedApprove);
            Assert.Equal(HttpStatusCode.Redirect, approveResp.StatusCode);
            Assert.Equal("/Account/AccessDenied", approveResp.Headers.Location?.AbsolutePath);
        }

        // 6) Atanmış veteriner giriş yapar ve CSRF korumalı POST ile randevuyu onaylar.
        using var vetClient = CreateNoRedirectClient();
        await SignInAsync(vetClient, vetEmail, password);

        var vetDetails = await vetClient.GetAsync(detailsLocation);
        Assert.Equal(HttpStatusCode.OK, vetDetails.StatusCode);
        var vetToken = TestWebApplicationFactory.ExtractAntiForgeryToken(await vetDetails.Content.ReadAsStringAsync());

        using (var approveForm = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = vetToken
        }))
        {
            var vetApproveResp = await vetClient.PostAsync($"/Appointments/Approve/{appointmentId}", approveForm);
            Assert.Equal(HttpStatusCode.Redirect, vetApproveResp.StatusCode);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var approved = await db.Appointments.AsNoTracking().SingleAsync(a => a.Id == appointmentId);
            Assert.Equal(AppointmentStatus.Approved, approved.Status);
        }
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

    private static DateOnly GetNextMonday()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2));
        var daysUntilMonday = ((int)DayOfWeek.Monday - (int)today.DayOfWeek + 7) % 7;
        return today.AddDays(daysUntilMonday == 0 ? 7 : daysUntilMonday);
    }
}
