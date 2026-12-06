using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Security;

namespace VetConnect.Tests;

// Tüm REST API uç noktalarını, LINQ filtreleme ve decimal raporlama doğruluğunu,
// DTO veri güvenliğini, ProblemDetails durum kodlarını (200/201/400/401/403/404/409),
// CSRF korumasını, pasif hesap engelini ve MVC-API ortak çakışma kuralını doğrular.
public sealed class RestApiIntegrationTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;

    public RestApiIntegrationTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private HttpClient CreateApiClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        HandleCookies = true
    });

    private sealed record SeededApiContext(
        string AdminEmail,
        string MemberAEmail,
        string MemberBEmail,
        string Vet1Email,
        string Password,
        int ClinicId,
        int ExamServiceId,
        int SurgeryServiceId,
        int InternalSpecialtyId,
        int SurgerySpecialtyId,
        int Vet1Id,
        int Vet2Id,
        int InactiveVetId,
        int PetAId,
        int PetBId,
        DateOnly FutureMonday);

    private async Task<SeededApiContext> SeedApiScenarioAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var adminEmail = $"api_admin_{suffix}@vetconnect.local";
        var memberAEmail = $"api_ma_{suffix}@vetconnect.local";
        var memberBEmail = $"api_mb_{suffix}@vetconnect.local";
        var vet1Email = $"api_v1_{suffix}@vetconnect.local";
        var vet2Email = $"api_v2_{suffix}@vetconnect.local";
        var inactiveVetEmail = $"api_v3_{suffix}@vetconnect.local";
        const string password = "StrongPassword1";

        var futureMonday = GetNextMonday();
        var clinicTz = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, clinicTz));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        async Task<ApplicationUser> CreateUserAsync(string email, string fullName, string role, string? phone = null)
        {
            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = fullName,
                PhoneNumber = phone,
                IsActive = true
            };
            Assert.True((await userManager.CreateAsync(user, password)).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(user, role)).Succeeded);
            return user;
        }

        await CreateUserAsync(adminEmail, "API Admin", AppRoles.Admin, "05550000001");
        var memberA = await CreateUserAsync(memberAEmail, "Uye A", AppRoles.Member, "05550000002");
        var memberB = await CreateUserAsync(memberBEmail, "Uye B", AppRoles.Member, "05550000003");
        var vet1User = await CreateUserAsync(vet1Email, "Dr. Selin Yildiz", AppRoles.Veterinarian, "05559998877");
        var vet2User = await CreateUserAsync(vet2Email, "Dr. Kemal Oz", AppRoles.Veterinarian, "05551112233");
        var inactiveVetUser = await CreateUserAsync(inactiveVetEmail, "Dr. Pasif Hekim", AppRoles.Veterinarian);

        var clinic = new Clinic
        {
            Name = $"API Klinik {suffix}",
            Address = "Serdivan, Sakarya",
            Phone = "0264 555 00 00",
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

        var examService = new Service { Clinic = clinic, Name = $"Muayene {suffix}", DurationMinutes = 30, Price = 650.25m, IsActive = true };
        var surgeryService = new Service { Clinic = clinic, Name = $"Cerrahi {suffix}", DurationMinutes = 60, Price = 1850.50m, IsActive = true };

        var internalSpec = new Specialty { Name = $"Dahiliye_{suffix}", Description = "Ic hastaliklari" };
        var surgerySpec = new Specialty { Name = $"Cerrahi_{suffix}", Description = "Operasyon" };

        var vet1 = new Veterinarian { User = vet1User, Clinic = clinic, LicenseNumber = $"API-V1-{suffix}", Title = "Uzm.", IsActive = true };
        var vet2 = new Veterinarian { User = vet2User, Clinic = clinic, LicenseNumber = $"API-V2-{suffix}", Title = "Op. Dr.", IsActive = true };
        var inactiveVet = new Veterinarian { User = inactiveVetUser, Clinic = clinic, LicenseNumber = $"API-V3-{suffix}", IsActive = false };

        db.AddRange(
            clinic, workingHour, examService, surgeryService, internalSpec, surgerySpec,
            vet1, vet2, inactiveVet,
            new VeterinarianSpecialty { Veterinarian = vet1, Specialty = internalSpec },
            new VeterinarianSpecialty { Veterinarian = vet2, Specialty = surgerySpec },
            new VeterinarianService { Veterinarian = vet1, Service = examService },
            new VeterinarianService { Veterinarian = vet2, Service = examService },
            new VeterinarianService { Veterinarian = vet2, Service = surgeryService },
            new VeterinarianService { Veterinarian = inactiveVet, Service = examService },
            new VeterinarianAvailability { Veterinarian = vet1, DayOfWeek = DayOfWeek.Monday, StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(17, 0), IsAvailable = true },
            new VeterinarianAvailability { Veterinarian = vet2, DayOfWeek = DayOfWeek.Monday, StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(17, 0), IsAvailable = true });

        var petA = new Pet { Owner = memberA, Name = "Mirmir", Species = "Kedi", IsActive = true };
        var petB = new Pet { Owner = memberB, Name = "Duman", Species = "Kopek", IsActive = true };
        db.AddRange(petA, petB);

        // PetA için 3 aşı kaydı: 1 geçmişte kalan, 1 10 gün sonra (yaklaşan!), 1 90 gün sonra (30 gün dışında)
        db.VaccinationRecords.AddRange(
            new VaccinationRecord
            {
                Pet = petA,
                Veterinarian = vet1,
                VaccineName = "Kuduz Asisi",
                AdministeredDate = today.AddDays(-200),
                NextDueDate = today.AddDays(10),
                BatchNumber = "LOT-10"
            },
            new VaccinationRecord
            {
                Pet = petA,
                Veterinarian = vet1,
                VaccineName = "Karma Asi",
                AdministeredDate = today.AddDays(-30),
                NextDueDate = today.AddDays(90),
                BatchNumber = "LOT-90"
            },
            new VaccinationRecord
            {
                Pet = petA,
                Veterinarian = vet1,
                VaccineName = "Eski Parazit",
                AdministeredDate = today.AddDays(-400),
                NextDueDate = today.AddDays(-5)
            },
            new VaccinationRecord
            {
                Pet = petB,
                Veterinarian = vet2,
                VaccineName = "Baska Hayvan Asisi",
                AdministeredDate = today.AddDays(-10),
                NextDueDate = today.AddDays(12)
            });

        await db.SaveChangesAsync();

        return new SeededApiContext(
            adminEmail, memberAEmail, memberBEmail, vet1Email, password,
            clinic.Id, examService.Id, surgeryService.Id, internalSpec.Id, surgerySpec.Id,
            vet1.Id, vet2.Id, inactiveVet.Id, petA.Id, petB.Id, futureMonday);
    }

    [Fact]
    public async Task VeterinariansAndAvailability_FilterCorrectlyAndHideSensitiveIdentityFields()
    {
        var ctx = await SeedApiScenarioAsync();
        using var client = CreateApiClient();

        // 1) Klinik bazlı sorguda yalnızca aktif veterinerler (Vet1 ve Vet2) dönmeli, pasif veteriner gelmemelidir.
        var allResp = await client.GetAsync($"/api/veterinarians?clinicId={ctx.ClinicId}");
        Assert.Equal(HttpStatusCode.OK, allResp.StatusCode);
        var rawJson = await allResp.Content.ReadAsStringAsync();

        Assert.Contains("Dr. Selin Yildiz", rawJson);
        Assert.Contains("Dr. Kemal Oz", rawJson);
        Assert.DoesNotContain("Dr. Pasif Hekim", rawJson);

        // Hassas Identity ve kişisel iletişim alanları kesinlikle JSON içinde olmamalıdır.
        AssertNoSensitiveFields(rawJson);
        Assert.DoesNotContain("05559998877", rawJson);
        Assert.DoesNotContain(ctx.Vet1Email, rawJson);

        // 2) LINQ hizmet ve uzmanlık filtrelemesi: SurgeryService + SurgerySpecialty -> yalnızca Vet2
        var filteredResp = await client.GetAsync(
            $"/api/veterinarians?clinicId={ctx.ClinicId}&serviceId={ctx.SurgeryServiceId}&specialtyId={ctx.SurgerySpecialtyId}");
        Assert.Equal(HttpStatusCode.OK, filteredResp.StatusCode);
        using var filteredDoc = JsonDocument.Parse(await filteredResp.Content.ReadAsStringAsync());
        var items = filteredDoc.RootElement.GetProperty("items");
        Assert.Equal(1, items.GetArrayLength());
        Assert.Equal(ctx.Vet2Id, items[0].GetProperty("id").GetInt32());

        // 3) Uygun saat sorgusu geçerli parametrelerde 200, geçersiz parametrelerde 400 ProblemDetails dönmelidir.
        var availResp = await client.GetAsync(
            $"/api/appointments/availability?serviceId={ctx.ExamServiceId}&date={ctx.FutureMonday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}&veterinarianId={ctx.Vet1Id}");
        Assert.Equal(HttpStatusCode.OK, availResp.StatusCode);
        var availJson = await availResp.Content.ReadAsStringAsync();
        Assert.Contains("09:00", availJson);

        var badAvailResp = await client.GetAsync("/api/appointments/availability?serviceId=0");
        Assert.Equal(HttpStatusCode.BadRequest, badAvailResp.StatusCode);
        Assert.Contains("problem+json", badAvailResp.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task VaccinationsApi_EnforcesOwnershipFiltersUpcomingAndReturns401ForAnonymous()
    {
        var ctx = await SeedApiScenarioAsync();

        // Anonim istek HTML Login yönlendirmesi değil, 401 ProblemDetails dönmelidir.
        using (var anonClient = CreateApiClient())
        {
            var anonResp = await anonClient.GetAsync($"/api/pets/{ctx.PetAId}/vaccinations");
            Assert.Equal(HttpStatusCode.Unauthorized, anonResp.StatusCode);
            Assert.Contains("problem+json", anonResp.Content.Headers.ContentType?.MediaType);
        }

        // Üye A kendi hayvanının aşı geçmişini tarih sırasıyla (yeni -> eski) görür.
        using var memberAClient = CreateApiClient();
        await SignInAsync(memberAClient, ctx.MemberAEmail, ctx.Password);

        var historyResp = await memberAClient.GetAsync($"/api/pets/{ctx.PetAId}/vaccinations");
        Assert.Equal(HttpStatusCode.OK, historyResp.StatusCode);
        var historyJson = await historyResp.Content.ReadAsStringAsync();
        AssertNoSensitiveFields(historyJson);

        using var historyDoc = JsonDocument.Parse(historyJson);
        var historyItems = historyDoc.RootElement.GetProperty("items");
        Assert.Equal(3, historyItems.GetArrayLength());
        Assert.Equal("Karma Asi", historyItems[0].GetProperty("vaccineName").GetString());
        Assert.Equal("Kuduz Asisi", historyItems[1].GetProperty("vaccineName").GetString());
        Assert.Equal("Eski Parazit", historyItems[2].GetProperty("vaccineName").GetString());

        // Yaklaşan aşılar (30 gün) yalnızca 10 gün sonraki Kuduz aşısını getirmelidir.
        var upcomingResp = await memberAClient.GetAsync($"/api/pets/{ctx.PetAId}/vaccinations/upcoming?days=30");
        Assert.Equal(HttpStatusCode.OK, upcomingResp.StatusCode);
        using var upcomingDoc = JsonDocument.Parse(await upcomingResp.Content.ReadAsStringAsync());
        Assert.Equal(1, upcomingDoc.RootElement.GetArrayLength());
        Assert.Equal("Kuduz Asisi", upcomingDoc.RootElement[0].GetProperty("vaccineName").GetString());

        // Geçersiz gün aralığı (days=999) -> 400 BadRequest
        var invalidDaysResp = await memberAClient.GetAsync($"/api/pets/{ctx.PetAId}/vaccinations/upcoming?days=999");
        Assert.Equal(HttpStatusCode.BadRequest, invalidDaysResp.StatusCode);

        // Üye A başka üyenin (Pet B) aşı geçmişine veya yaklaşan aşılarına erişemez -> 403 Forbidden
        var otherHistoryResp = await memberAClient.GetAsync($"/api/pets/{ctx.PetBId}/vaccinations");
        Assert.Equal(HttpStatusCode.Forbidden, otherHistoryResp.StatusCode);

        var otherUpcomingResp = await memberAClient.GetAsync($"/api/pets/{ctx.PetBId}/vaccinations/upcoming?days=30");
        Assert.Equal(HttpStatusCode.Forbidden, otherUpcomingResp.StatusCode);
    }

    [Fact]
    public async Task AppointmentsApi_EnforcesCsrf201Created409Conflict403DetailAndSharedMvcConflict()
    {
        var ctx = await SeedApiScenarioAsync();
        var clinicTz = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
        var slot0900Utc = TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(ctx.FutureMonday.ToDateTime(new TimeOnly(9, 0)), DateTimeKind.Unspecified),
            clinicTz);
        var slot1000Utc = TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(ctx.FutureMonday.ToDateTime(new TimeOnly(10, 0)), DateTimeKind.Unspecified),
            clinicTz);

        // 1) Anonim GET /api/appointments -> 401 (HTML redirect yok!)
        using (var anonClient = CreateApiClient())
        {
            var anonAppts = await anonClient.GetAsync("/api/appointments");
            Assert.Equal(HttpStatusCode.Unauthorized, anonAppts.StatusCode);
        }

        // 2) Üye A oturum açar.
        using var memberAClient = CreateApiClient();
        await SignInAsync(memberAClient, ctx.MemberAEmail, ctx.Password);

        // CSRF token olmadan POST /api/appointments -> 400 BadRequest!
        var noCsrfResp = await memberAClient.PostAsJsonAsync("/api/appointments", new
        {
            petId = ctx.PetAId,
            veterinarianId = ctx.Vet1Id,
            serviceId = ctx.ExamServiceId,
            startTimeUtc = slot0900Utc,
            ownerNotes = "CSRF testi"
        });
        Assert.Equal(HttpStatusCode.BadRequest, noCsrfResp.StatusCode);

        // CSRF token alıp sahte fiyat/durum alanlarıyla birlikte POST /api/appointments -> 201 Created + Location + gerçek DB değerleri!
        var csrfToken = await FetchCsrfTokenAsync(memberAClient);
        using var createMsg = new HttpRequestMessage(HttpMethod.Post, "/api/appointments")
        {
            Content = JsonContent.Create(new
            {
                petId = ctx.PetAId,
                veterinarianId = ctx.Vet1Id,
                serviceId = ctx.ExamServiceId,
                startTimeUtc = slot0900Utc,
                ownerNotes = "API randevu",
                servicePriceSnapshot = 1.00m,
                status = "Approved"
            })
        };
        createMsg.Headers.Add("X-CSRF-TOKEN", csrfToken);

        var createResp = await memberAClient.SendAsync(createMsg);
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        Assert.NotNull(createResp.Headers.Location);

        var createdJson = await createResp.Content.ReadAsStringAsync();
        AssertNoSensitiveFields(createdJson);

        using var createdDoc = JsonDocument.Parse(createdJson);
        var createdId = createdDoc.RootElement.GetProperty("id").GetInt32();
        Assert.Equal("Pending", createdDoc.RootElement.GetProperty("status").GetString());
        Assert.Equal(650.25m, createdDoc.RootElement.GetProperty("servicePriceSnapshot").GetDecimal());
        Assert.Equal(30, createdDoc.RootElement.GetProperty("serviceDurationMinutesSnapshot").GetInt32());

        // 3) Üye B aynı saat için API'den randevu denediğinde 409 Conflict almalıdır.
        using var memberBClient = CreateApiClient();
        await SignInAsync(memberBClient, ctx.MemberBEmail, ctx.Password);
        var csrfB = await FetchCsrfTokenAsync(memberBClient);

        using var conflictMsg = new HttpRequestMessage(HttpMethod.Post, "/api/appointments")
        {
            Content = JsonContent.Create(new
            {
                petId = ctx.PetBId,
                veterinarianId = ctx.Vet1Id,
                serviceId = ctx.ExamServiceId,
                startTimeUtc = slot0900Utc
            })
        };
        conflictMsg.Headers.Add("X-CSRF-TOKEN", csrfB);

        var conflictResp = await memberBClient.SendAsync(conflictMsg);
        Assert.Equal(HttpStatusCode.Conflict, conflictResp.StatusCode);
        Assert.Contains("problem+json", conflictResp.Content.Headers.ContentType?.MediaType);

        // 4) Üye B, Üye A'nın randevu detayını okuyamamalıdır (403 Forbidden) ve listesinde görmemelidir.
        var forbiddenDetail = await memberBClient.GetAsync($"/api/appointments/{createdId}");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenDetail.StatusCode);

        var memberBList = await memberBClient.GetAsync("/api/appointments");
        Assert.Equal(HttpStatusCode.OK, memberBList.StatusCode);
        using var listBDoc = JsonDocument.Parse(await memberBList.Content.ReadAsStringAsync());
        Assert.Equal(0, listBDoc.RootElement.GetProperty("totalCount").GetInt32());

        // 5) MVC-API ortak çakışma kuralı: Üye B MVC üzerinden 10:00'a randevu alır;
        // ardından Üye A aynı 10:00 saati için REST API'den istek attığında 409 Conflict almalıdır!
        var mvcGet = await memberBClient.GetAsync("/Appointments/Create");
        var mvcToken = TestWebApplicationFactory.ExtractAntiForgeryToken(await mvcGet.Content.ReadAsStringAsync());
        using (var mvcForm = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = mvcToken,
            ["PetId"] = ctx.PetBId.ToString(CultureInfo.InvariantCulture),
            ["ServiceId"] = ctx.ExamServiceId.ToString(CultureInfo.InvariantCulture),
            ["VeterinarianId"] = ctx.Vet1Id.ToString(CultureInfo.InvariantCulture),
            ["Date"] = ctx.FutureMonday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["StartTimeLocal"] = "10:00",
            ["OwnerNotes"] = "MVC uzerinden"
        }))
        {
            var mvcPost = await memberBClient.PostAsync("/Appointments/Create", mvcForm);
            Assert.Equal(HttpStatusCode.Redirect, mvcPost.StatusCode);
        }

        using var crossConflictMsg = new HttpRequestMessage(HttpMethod.Post, "/api/appointments")
        {
            Content = JsonContent.Create(new
            {
                petId = ctx.PetAId,
                veterinarianId = ctx.Vet1Id,
                serviceId = ctx.ExamServiceId,
                startTimeUtc = slot1000Utc
            })
        };
        crossConflictMsg.Headers.Add("X-CSRF-TOKEN", csrfToken);

        var crossConflictResp = await memberAClient.SendAsync(crossConflictMsg);
        Assert.Equal(HttpStatusCode.Conflict, crossConflictResp.StatusCode);
    }

    [Fact]
    public async Task ServiceReportsApi_EnforcesAdminOnlyAndSumsOnlyCompletedExactDecimals()
    {
        var ctx = await SeedApiScenarioAsync();
        var clinicTz = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

        // Raporlama için farklı durumlarda randevular ekliyoruz:
        // ExamService: 2 Completed (650.25 + 650.25 = 1300.50), 1 Pending (dahil edilmemeli), 1 Cancelled (dahil edilmemeli)
        // SurgeryService: 1 Completed (1850.50), 1 Rejected (dahil edilmemeli)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            DateTime Utc(int hour) => TimeZoneInfo.ConvertTimeToUtc(
                DateTime.SpecifyKind(ctx.FutureMonday.ToDateTime(new TimeOnly(hour, 0)), DateTimeKind.Unspecified),
                clinicTz);

            db.Appointments.AddRange(
                new Appointment { PetId = ctx.PetAId, VeterinarianId = ctx.Vet1Id, ServiceId = ctx.ExamServiceId, StartTimeUtc = Utc(9), EndTimeUtc = Utc(9).AddMinutes(30), ServiceDurationMinutesSnapshot = 30, ServicePriceSnapshot = 650.25m, Status = AppointmentStatus.Completed },
                new Appointment { PetId = ctx.PetAId, VeterinarianId = ctx.Vet1Id, ServiceId = ctx.ExamServiceId, StartTimeUtc = Utc(10), EndTimeUtc = Utc(10).AddMinutes(30), ServiceDurationMinutesSnapshot = 30, ServicePriceSnapshot = 650.25m, Status = AppointmentStatus.Completed },
                new Appointment { PetId = ctx.PetAId, VeterinarianId = ctx.Vet1Id, ServiceId = ctx.ExamServiceId, StartTimeUtc = Utc(11), EndTimeUtc = Utc(11).AddMinutes(30), ServiceDurationMinutesSnapshot = 30, ServicePriceSnapshot = 650.25m, Status = AppointmentStatus.Pending },
                new Appointment { PetId = ctx.PetAId, VeterinarianId = ctx.Vet1Id, ServiceId = ctx.ExamServiceId, StartTimeUtc = Utc(12), EndTimeUtc = Utc(12).AddMinutes(30), ServiceDurationMinutesSnapshot = 30, ServicePriceSnapshot = 650.25m, Status = AppointmentStatus.Cancelled },
                new Appointment { PetId = ctx.PetBId, VeterinarianId = ctx.Vet2Id, ServiceId = ctx.SurgeryServiceId, StartTimeUtc = Utc(13), EndTimeUtc = Utc(14), ServiceDurationMinutesSnapshot = 60, ServicePriceSnapshot = 1850.50m, Status = AppointmentStatus.Completed },
                new Appointment { PetId = ctx.PetBId, VeterinarianId = ctx.Vet2Id, ServiceId = ctx.SurgeryServiceId, StartTimeUtc = Utc(15), EndTimeUtc = Utc(16), ServiceDurationMinutesSnapshot = 60, ServicePriceSnapshot = 1850.50m, Status = AppointmentStatus.Rejected });
            await db.SaveChangesAsync();
        }

        // Anonim -> 401
        using (var anonClient = CreateApiClient())
        {
            var anonResp = await anonClient.GetAsync("/api/reports/services");
            Assert.Equal(HttpStatusCode.Unauthorized, anonResp.StatusCode);
        }

        // Üye -> 403 ProblemDetails
        using (var memberClient = CreateApiClient())
        {
            await SignInAsync(memberClient, ctx.MemberAEmail, ctx.Password);
            var memberResp = await memberClient.GetAsync("/api/reports/services");
            Assert.Equal(HttpStatusCode.Forbidden, memberResp.StatusCode);
            Assert.Contains("problem+json", memberResp.Content.Headers.ContentType?.MediaType);
        }

        // Veteriner -> 403 ProblemDetails
        using (var vetClient = CreateApiClient())
        {
            await SignInAsync(vetClient, ctx.Vet1Email, ctx.Password);
            var vetResp = await vetClient.GetAsync("/api/reports/services");
            Assert.Equal(HttpStatusCode.Forbidden, vetResp.StatusCode);
        }

        // Admin -> 200 OK ve kesin decimal toplam doğrulaması
        using var adminClient = CreateApiClient();
        await SignInAsync(adminClient, ctx.AdminEmail, ctx.Password);

        var dayText = ctx.FutureMonday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var reportResp = await adminClient.GetAsync($"/api/reports/services?fromDate={dayText}&toDate={dayText}");
        Assert.Equal(HttpStatusCode.OK, reportResp.StatusCode);

        using var doc = JsonDocument.Parse(await reportResp.Content.ReadAsStringAsync());
        var servicesArray = doc.RootElement.GetProperty("services");

        var examRow = servicesArray.EnumerateArray().Single(e => e.GetProperty("serviceId").GetInt32() == ctx.ExamServiceId);
        Assert.Equal(4, examRow.GetProperty("totalAppointmentsCount").GetInt32());
        Assert.Equal(2, examRow.GetProperty("completedAppointmentsCount").GetInt32());
        Assert.Equal(1300.50m, examRow.GetProperty("completedServicesFeeTotal").GetDecimal());

        var surgeryRow = servicesArray.EnumerateArray().Single(e => e.GetProperty("serviceId").GetInt32() == ctx.SurgeryServiceId);
        Assert.Equal(2, surgeryRow.GetProperty("totalAppointmentsCount").GetInt32());
        Assert.Equal(1, surgeryRow.GetProperty("completedAppointmentsCount").GetInt32());
        Assert.Equal(1850.50m, surgeryRow.GetProperty("completedServicesFeeTotal").GetDecimal());

        // Ters tarih aralığı -> 400 BadRequest
        var badRangeResp = await adminClient.GetAsync("/api/reports/services?fromDate=2026-12-20&toDate=2026-12-10");
        Assert.Equal(HttpStatusCode.BadRequest, badRangeResp.StatusCode);
    }

    [Fact]
    public async Task DeactivatedAccount_IsBlockedOnApiWith401()
    {
        var ctx = await SeedApiScenarioAsync();
        using var client = CreateApiClient();
        await SignInAsync(client, ctx.MemberAEmail, ctx.Password);

        var beforeResp = await client.GetAsync("/api/appointments");
        Assert.Equal(HttpStatusCode.OK, beforeResp.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync(ctx.MemberAEmail);
            Assert.NotNull(user);
            user.IsActive = false;
            Assert.True((await userManager.UpdateAsync(user)).Succeeded);
        }

        // Pasifleştirilmiş hesabın mevcut çereziyle API isteği 401 ProblemDetails ile reddedilmelidir.
        var afterResp = await client.GetAsync("/api/appointments");
        Assert.Equal(HttpStatusCode.Unauthorized, afterResp.StatusCode);
        Assert.Contains("problem+json", afterResp.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task OpenApiDocument_AvailableInDevelopmentAndDisabledInProduction()
    {
        using (var devClient = CreateApiClient())
        {
            var devResp = await devClient.GetAsync("/openapi/v1.json");
            Assert.Equal(HttpStatusCode.OK, devResp.StatusCode);
            var json = await devResp.Content.ReadAsStringAsync();
            Assert.Contains("/api/veterinarians", json);
            Assert.Contains("/api/appointments", json);
            Assert.Contains("/api/reports/services", json);
        }

        await using var prodFactory = new TestWebApplicationFactory("Production");
        using var prodClient = prodFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
        var prodResp = await prodClient.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.NotFound, prodResp.StatusCode);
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

    private static void AssertNoSensitiveFields(string json)
    {
        string[] forbiddenKeys =
        [
            "passwordHash",
            "securityStamp",
            "concurrencyStamp",
            "phoneNumber",
            "ownerId",
            "userId",
            "licenseNumber"
        ];

        foreach (var key in forbiddenKeys)
        {
            Assert.DoesNotContain($"\"{key}\"", json, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static DateOnly GetNextMonday()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2));
        var daysUntilMonday = ((int)DayOfWeek.Monday - (int)today.DayOfWeek + 7) % 7;
        return today.AddDays(daysUntilMonday == 0 ? 7 : daysUntilMonday);
    }
}
