using System.Security.Claims;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Security;
using VetConnect.Web.Services;

namespace VetConnect.Tests;

// Ortak randevu servisinin doğrulama, çakışma, uygun saat hesaplama, durum geçişi,
// güncelleme, güvenli silme ve yetkilendirme kurallarını gerçek SQLite üzerinde doğrular.
public sealed class AppointmentServiceTests
{
    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class TestFixture : IAsyncDisposable
    {
        public required SqliteConnection Connection { get; init; }
        public required ApplicationDbContext DbContext { get; init; }
        public required AppointmentService Service { get; init; }
        public required TimeZoneInfo ClinicTimeZone { get; init; }

        public required ApplicationUser AdminUser { get; init; }
        public required ApplicationUser MemberAUser { get; init; }
        public required ApplicationUser MemberBUser { get; init; }
        public required ApplicationUser Vet1User { get; init; }
        public required ApplicationUser Vet2User { get; init; }
        public required ApplicationUser InactiveVetUser { get; init; }

        public required Clinic Clinic { get; init; }
        public required Service ExamService { get; init; }      // 30 dk, 650 TL
        public required Service SurgeryService { get; init; }   // 60 dk, 1800 TL (sadece Vet2)
        public required Veterinarian Vet1 { get; init; }
        public required Veterinarian Vet2 { get; init; }
        public required Veterinarian InactiveVet { get; init; }
        public required Pet PetA { get; init; }
        public required Pet PetB { get; init; }

        // Test saati: 7 Aralık 2026 Pazartesi 08:00 (Europe/Istanbul = 05:00 UTC)
        public DateOnly Monday { get; } = new(2026, 12, 7);
        public DateOnly SundayClosed { get; } = new(2026, 12, 13);

        public DateTime LocalToUtc(DateOnly date, int hour, int minute) =>
            AppointmentService.ConvertClinicLocalToUtc(date, new TimeOnly(hour, minute), ClinicTimeZone);

        public static ClaimsPrincipal Principal(string userId, params string[] roles)
        {
            var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId) };
            claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
            return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
        }

        public async ValueTask DisposeAsync()
        {
            await DbContext.DisposeAsync();
            await Connection.DisposeAsync();
        }
    }

    private static async Task<TestFixture> CreateFixtureAsync(DateTimeOffset? fixedUtcNow = null)
    {
        var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;

        var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();

        var adminUser = new ApplicationUser { Id = "u-admin", UserName = "admin@local", Email = "admin@local", FullName = "Admin", IsActive = true };
        var memberAUser = new ApplicationUser { Id = "u-member-a", UserName = "a@local", Email = "a@local", FullName = "Uye A", IsActive = true };
        var memberBUser = new ApplicationUser { Id = "u-member-b", UserName = "b@local", Email = "b@local", FullName = "Uye B", IsActive = true };
        var vet1User = new ApplicationUser { Id = "u-vet-1", UserName = "v1@local", Email = "v1@local", FullName = "Dr. Ayse", IsActive = true };
        var vet2User = new ApplicationUser { Id = "u-vet-2", UserName = "v2@local", Email = "v2@local", FullName = "Dr. Mehmet", IsActive = true };
        var inactiveVetUser = new ApplicationUser { Id = "u-vet-3", UserName = "v3@local", Email = "v3@local", FullName = "Dr. Pasif", IsActive = true };

        var clinic = new Clinic
        {
            Name = "Sakarya Veteriner",
            Address = "Serdivan",
            Phone = "0264",
            TimeZoneId = "Europe/Istanbul",
            IsActive = true
        };

        var mondayHours = new ClinicWorkingHour
        {
            Clinic = clinic,
            DayOfWeek = DayOfWeek.Monday,
            OpenTime = new TimeOnly(9, 0),
            CloseTime = new TimeOnly(17, 0),
            IsClosed = false
        };

        var sundayClosed = new ClinicWorkingHour
        {
            Clinic = clinic,
            DayOfWeek = DayOfWeek.Sunday,
            IsClosed = true
        };

        var examService = new Service { Clinic = clinic, Name = "Genel Muayene", DurationMinutes = 30, Price = 650.00m, IsActive = true };
        var surgeryService = new Service { Clinic = clinic, Name = "Cerrahi", DurationMinutes = 60, Price = 1800.00m, IsActive = true };

        var vet1 = new Veterinarian { User = vet1User, Clinic = clinic, LicenseNumber = "VET-01", Title = "Uzm.", IsActive = true };
        var vet2 = new Veterinarian { User = vet2User, Clinic = clinic, LicenseNumber = "VET-02", Title = "Dr.", IsActive = true };
        var inactiveVet = new Veterinarian { User = inactiveVetUser, Clinic = clinic, LicenseNumber = "VET-03", IsActive = false };

        var vs1 = new VeterinarianService { Veterinarian = vet1, Service = examService };
        var vs2 = new VeterinarianService { Veterinarian = vet2, Service = examService };
        var vs3 = new VeterinarianService { Veterinarian = vet2, Service = surgeryService };
        var vs4 = new VeterinarianService { Veterinarian = inactiveVet, Service = examService };

        // Vet1 Pazartesi 09:00-12:00 müsait; Vet2 Pazartesi 09:00-17:00 müsait.
        var avail1 = new VeterinarianAvailability
        {
            Veterinarian = vet1,
            DayOfWeek = DayOfWeek.Monday,
            StartTime = new TimeOnly(9, 0),
            EndTime = new TimeOnly(12, 0),
            IsAvailable = true
        };
        var avail2 = new VeterinarianAvailability
        {
            Veterinarian = vet2,
            DayOfWeek = DayOfWeek.Monday,
            StartTime = new TimeOnly(9, 0),
            EndTime = new TimeOnly(17, 0),
            IsAvailable = true
        };
        var avail3 = new VeterinarianAvailability
        {
            Veterinarian = inactiveVet,
            DayOfWeek = DayOfWeek.Monday,
            StartTime = new TimeOnly(9, 0),
            EndTime = new TimeOnly(12, 0),
            IsAvailable = true
        };

        var petA = new Pet { Owner = memberAUser, Name = "Boncuk", Species = "Kedi", IsActive = true };
        var petB = new Pet { Owner = memberBUser, Name = "Karabas", Species = "Kopek", IsActive = true };

        db.AddRange(
            adminUser, memberAUser, memberBUser, vet1User, vet2User, inactiveVetUser,
            clinic, mondayHours, sundayClosed, examService, surgeryService,
            vet1, vet2, inactiveVet, vs1, vs2, vs3, vs4,
            avail1, avail2, avail3, petA, petB);
        await db.SaveChangesAsync();

        var clinicTz = AppointmentService.ResolveClinicTimeZone(clinic.TimeZoneId);
        // Varsayılan "şimdi": 7 Aralık 2026 Pazartesi 08:00 yerel saat (05:00 UTC)
        var nowUtc = fixedUtcNow ?? new DateTimeOffset(2026, 12, 7, 5, 0, 0, TimeSpan.Zero);

        var service = new AppointmentService(
            db,
            new ResourceOwnershipService(db),
            new FixedTimeProvider(nowUtc),
            Options.Create(new AppointmentSchedulingOptions { SlotStepMinutes = 15 }),
            NullLogger<AppointmentService>.Instance);

        return new TestFixture
        {
            Connection = connection,
            DbContext = db,
            Service = service,
            ClinicTimeZone = clinicTz,
            AdminUser = adminUser,
            MemberAUser = memberAUser,
            MemberBUser = memberBUser,
            Vet1User = vet1User,
            Vet2User = vet2User,
            InactiveVetUser = inactiveVetUser,
            Clinic = clinic,
            ExamService = examService,
            SurgeryService = surgeryService,
            Vet1 = vet1,
            Vet2 = vet2,
            InactiveVet = inactiveVet,
            PetA = petA,
            PetB = petB
        };
    }

    [Fact]
    public async Task CreateAppointment_ValidRequest_AssignsPendingAndPreservesSnapshots()
    {
        await using var fx = await CreateFixtureAsync();
        var memberA = TestFixture.Principal(fx.MemberAUser.Id, AppRoles.Member);
        var startUtc = fx.LocalToUtc(fx.Monday, 9, 0);

        var result = await fx.Service.CreateAppointmentAsync(memberA, new CreateAppointmentRequest
        {
            PetId = fx.PetA.Id,
            VeterinarianId = fx.Vet1.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = startUtc,
            OwnerNotes = "Genel kontrol"
        });

        Assert.True(result.Succeeded);
        Assert.NotNull(result.Data);
        Assert.Equal(AppointmentStatus.Pending, result.Data.Status);
        Assert.Equal(startUtc, result.Data.StartTimeUtc);
        Assert.Equal(startUtc.AddMinutes(30), result.Data.EndTimeUtc);
        Assert.Equal(30, result.Data.ServiceDurationMinutesSnapshot);
        Assert.Equal(650.00m, result.Data.ServicePriceSnapshot);

        // Hizmetin ücreti ve süresi sonradan değişse bile mevcut randevu snapshot'ı bozulmamalıdır.
        var svc = await fx.DbContext.Services.SingleAsync(s => s.Id == fx.ExamService.Id);
        svc.Price = 999.00m;
        svc.DurationMinutes = 45;
        await fx.DbContext.SaveChangesAsync();

        var reloaded = await fx.Service.GetAppointmentByIdAsync(memberA, result.Data.Id);
        Assert.True(reloaded.Succeeded);
        Assert.Equal(650.00m, reloaded.Data!.ServicePriceSnapshot);
        Assert.Equal(30, reloaded.Data.ServiceDurationMinutesSnapshot);
    }

    [Fact]
    public async Task CreateAppointment_ValidationAndOwnershipGuards_RejectAllInvalidRequests()
    {
        await using var fx = await CreateFixtureAsync();
        var memberA = TestFixture.Principal(fx.MemberAUser.Id, AppRoles.Member);

        // 1) Başka kullanıcının hayvanıyla randevu girişimi -> Forbidden (IDOR koruması)
        var otherPet = await fx.Service.CreateAppointmentAsync(memberA, new CreateAppointmentRequest
        {
            PetId = fx.PetB.Id,
            VeterinarianId = fx.Vet1.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 9, 0)
        });
        Assert.Equal(ServiceStatusCode.Forbidden, otherPet.StatusCode);

        // 2) Pasif veteriner -> ValidationError
        var inactiveVet = await fx.Service.CreateAppointmentAsync(memberA, new CreateAppointmentRequest
        {
            PetId = fx.PetA.Id,
            VeterinarianId = fx.InactiveVet.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 9, 0)
        });
        Assert.Equal(ServiceStatusCode.ValidationError, inactiveVet.StatusCode);

        // 3) Hizmeti sunmayan veteriner (Vet1 Cerrahi sunmuyor) -> ValidationError
        var wrongService = await fx.Service.CreateAppointmentAsync(memberA, new CreateAppointmentRequest
        {
            PetId = fx.PetA.Id,
            VeterinarianId = fx.Vet1.Id,
            ServiceId = fx.SurgeryService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 9, 0)
        });
        Assert.Equal(ServiceStatusCode.ValidationError, wrongService.StatusCode);

        // 4) Geçmiş tarih/saat (07:30 yerel < 08:00 şimdi) -> ValidationError
        var pastTime = await fx.Service.CreateAppointmentAsync(memberA, new CreateAppointmentRequest
        {
            PetId = fx.PetA.Id,
            VeterinarianId = fx.Vet1.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 7, 30)
        });
        Assert.Equal(ServiceStatusCode.ValidationError, pastTime.StatusCode);

        // 5) Klinik çalışma saatleri dışı (Pazar kapalı + Pazartesi 16:45-17:15 kapanışı aşıyor)
        var closedDay = await fx.Service.CreateAppointmentAsync(memberA, new CreateAppointmentRequest
        {
            PetId = fx.PetA.Id,
            VeterinarianId = fx.Vet2.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.SundayClosed, 10, 0)
        });
        Assert.Equal(ServiceStatusCode.ValidationError, closedDay.StatusCode);

        var pastClinicClose = await fx.Service.CreateAppointmentAsync(memberA, new CreateAppointmentRequest
        {
            PetId = fx.PetA.Id,
            VeterinarianId = fx.Vet2.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 16, 45)
        });
        Assert.Equal(ServiceStatusCode.ValidationError, pastClinicClose.StatusCode);

        // 6) Veteriner müsaitliği dışı (Vet1 12:00'de bitiriyor, 13:00 talep ediliyor)
        var outsideVetShift = await fx.Service.CreateAppointmentAsync(memberA, new CreateAppointmentRequest
        {
            PetId = fx.PetA.Id,
            VeterinarianId = fx.Vet1.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 13, 0)
        });
        Assert.Equal(ServiceStatusCode.ValidationError, outsideVetShift.StatusCode);

        // 7) Hizmet süresinin müsaitlik sınırını aşması (Vet1 12:00 bitiş, 11:45'te 30 dk -> 12:15 taşar!)
        var overflowShift = await fx.Service.CreateAppointmentAsync(memberA, new CreateAppointmentRequest
        {
            PetId = fx.PetA.Id,
            VeterinarianId = fx.Vet1.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 11, 45)
        });
        Assert.Equal(ServiceStatusCode.ValidationError, overflowShift.StatusCode);
    }

    [Fact]
    public async Task ConflictRules_EnforceAllOverlapShapesSequentialSamePetAndReleasedSlots()
    {
        await using var fx = await CreateFixtureAsync();
        var memberA = TestFixture.Principal(fx.MemberAUser.Id, AppRoles.Member);
        var memberB = TestFixture.Principal(fx.MemberBUser.Id, AppRoles.Member);
        var vet2Principal = TestFixture.Principal(fx.Vet2User.Id, AppRoles.Veterinarian);

        // Vet2 için 10:00–11:00 (60 dk Cerrahi, Pending) randevusu açıyoruz.
        var baseAppt = await fx.Service.CreateAppointmentAsync(memberA, new CreateAppointmentRequest
        {
            PetId = fx.PetA.Id,
            VeterinarianId = fx.Vet2.Id,
            ServiceId = fx.SurgeryService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 10, 0)
        });
        Assert.True(baseAppt.Succeeded);

        // 1) Aynı saatte başlayan çakışma (10:00–10:30)
        var exactOverlap = await fx.Service.CreateAppointmentAsync(memberB, new CreateAppointmentRequest
        {
            PetId = fx.PetB.Id,
            VeterinarianId = fx.Vet2.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 10, 0)
        });
        Assert.Equal(ServiceStatusCode.Conflict, exactOverlap.StatusCode);

        // 2) Kısmen örtüşen (09:45–10:15 ve 10:45–11:15)
        var partialBefore = await fx.Service.CreateAppointmentAsync(memberB, new CreateAppointmentRequest
        {
            PetId = fx.PetB.Id,
            VeterinarianId = fx.Vet2.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 9, 45)
        });
        Assert.Equal(ServiceStatusCode.Conflict, partialBefore.StatusCode);

        var partialAfter = await fx.Service.CreateAppointmentAsync(memberB, new CreateAppointmentRequest
        {
            PetId = fx.PetB.Id,
            VeterinarianId = fx.Vet2.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 10, 45)
        });
        Assert.Equal(ServiceStatusCode.Conflict, partialAfter.StatusCode);

        // 3) Tamamen içinde kalan (10:15–10:45)
        var insideOverlap = await fx.Service.CreateAppointmentAsync(memberB, new CreateAppointmentRequest
        {
            PetId = fx.PetB.Id,
            VeterinarianId = fx.Vet2.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 10, 15)
        });
        Assert.Equal(ServiceStatusCode.Conflict, insideOverlap.StatusCode);

        // 4) Başka randevuyu tamamen kapsayan: 09:00–09:30 oluşturup 09:00–10:00 (60 dk) ile kapsamayı test edelim.
        var shortAppt = await fx.Service.CreateAppointmentAsync(memberB, new CreateAppointmentRequest
        {
            PetId = fx.PetB.Id,
            VeterinarianId = fx.Vet2.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 9, 15)
        });
        Assert.True(shortAppt.Succeeded);

        var enclosingOverlap = await fx.Service.CreateAppointmentAsync(memberB, new CreateAppointmentRequest
        {
            PetId = fx.PetB.Id,
            VeterinarianId = fx.Vet2.Id,
            ServiceId = fx.SurgeryService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 9, 0)
        });
        Assert.Equal(ServiceStatusCode.Conflict, enclosingOverlap.StatusCode);

        // 5) Ardışık (bitişi = başlangıcı) randevu 11:00–11:30 kabul edilmelidir!
        var backToBack = await fx.Service.CreateAppointmentAsync(memberB, new CreateAppointmentRequest
        {
            PetId = fx.PetB.Id,
            VeterinarianId = fx.Vet2.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 11, 0)
        });
        Assert.True(backToBack.Succeeded);

        // 6) Farklı veterinerde (Vet1) farklı hayvan için aynı saat 10:00–10:30 kabul edilmelidir!
        var differentVet = await fx.Service.CreateAppointmentAsync(memberB, new CreateAppointmentRequest
        {
            PetId = fx.PetB.Id,
            VeterinarianId = fx.Vet1.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 10, 0)
        });
        Assert.True(differentVet.Succeeded);

        // 7) Aynı evcil hayvan (PetA) farklı veterinerde (Vet1) çakışan saatte (10:15–10:45) reddedilmelidir!
        var samePetConflict = await fx.Service.CreateAppointmentAsync(memberA, new CreateAppointmentRequest
        {
            PetId = fx.PetA.Id,
            VeterinarianId = fx.Vet1.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 10, 30)
        });
        Assert.Equal(ServiceStatusCode.Conflict, samePetConflict.StatusCode);

        // 8) İptal (Cancelled) ve Ret (Rejected) sonrası saat yeniden rezerve edilebilmelidir!
        var rejectRes = await fx.Service.RejectAppointmentAsync(vet2Principal, baseAppt.Data!.Id, "Hekim uygun degil");
        Assert.True(rejectRes.Succeeded);

        var rebookedAfterReject = await fx.Service.CreateAppointmentAsync(memberA, new CreateAppointmentRequest
        {
            PetId = fx.PetA.Id,
            VeterinarianId = fx.Vet2.Id,
            ServiceId = fx.SurgeryService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 10, 0)
        });
        Assert.True(rebookedAfterReject.Succeeded);

        var cancelRes = await fx.Service.CancelAppointmentAsync(memberA, rebookedAfterReject.Data!.Id, "Plan degisti");
        Assert.True(cancelRes.Succeeded);

        var rebookedAfterCancel = await fx.Service.CreateAppointmentAsync(memberA, new CreateAppointmentRequest
        {
            PetId = fx.PetA.Id,
            VeterinarianId = fx.Vet2.Id,
            ServiceId = fx.SurgeryService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 10, 0)
        });
        Assert.True(rebookedAfterCancel.Succeeded);
    }

    [Fact]
    public async Task AuthorizationStateTransitionsUpdateAndSafeDelete_AreEnforcedStrictly()
    {
        await using var fx = await CreateFixtureAsync();
        var admin = TestFixture.Principal(fx.AdminUser.Id, AppRoles.Admin);
        var memberA = TestFixture.Principal(fx.MemberAUser.Id, AppRoles.Member);
        var memberB = TestFixture.Principal(fx.MemberBUser.Id, AppRoles.Member);
        var vet1 = TestFixture.Principal(fx.Vet1User.Id, AppRoles.Veterinarian);
        var vet2 = TestFixture.Principal(fx.Vet2User.Id, AppRoles.Veterinarian);

        var created = await fx.Service.CreateAppointmentAsync(memberA, new CreateAppointmentRequest
        {
            PetId = fx.PetA.Id,
            VeterinarianId = fx.Vet1.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 9, 0)
        });
        Assert.True(created.Succeeded);
        var apptId = created.Data!.Id;

        // Yetkisiz görüntüleme ve onay/ret reddedilmelidir.
        Assert.Equal(ServiceStatusCode.Forbidden, (await fx.Service.GetAppointmentByIdAsync(memberB, apptId)).StatusCode);
        Assert.Equal(ServiceStatusCode.Forbidden, (await fx.Service.GetAppointmentByIdAsync(vet2, apptId)).StatusCode);
        Assert.Equal(ServiceStatusCode.Forbidden, (await fx.Service.ApproveAppointmentAsync(memberA, apptId)).StatusCode);
        Assert.Equal(ServiceStatusCode.Forbidden, (await fx.Service.ApproveAppointmentAsync(vet2, apptId)).StatusCode);
        Assert.Equal(ServiceStatusCode.Forbidden, (await fx.Service.RejectAppointmentAsync(vet2, apptId, "Yetkisiz")).StatusCode);

        // Güncelleme: kendi eski aralığıyla örtüşen (09:15–09:45) yeni saate taşıma kendini çakışma saymamalıdır.
        var selfShiftUpdate = await fx.Service.UpdateAppointmentAsync(memberA, apptId, new UpdateAppointmentRequest
        {
            VeterinarianId = fx.Vet1.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 9, 15),
            OwnerNotes = "15 dk ertelendi"
        });
        Assert.True(selfShiftUpdate.Succeeded);
        Assert.Equal(fx.LocalToUtc(fx.Monday, 9, 15), selfShiftUpdate.Data!.StartTimeUtc);

        // Başka bir aktif randevunun üzerine güncelleme reddedilmelidir.
        var secondAppt = await fx.Service.CreateAppointmentAsync(memberB, new CreateAppointmentRequest
        {
            PetId = fx.PetB.Id,
            VeterinarianId = fx.Vet1.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 10, 0)
        });
        Assert.True(secondAppt.Succeeded);

        var conflictingUpdate = await fx.Service.UpdateAppointmentAsync(memberA, apptId, new UpdateAppointmentRequest
        {
            VeterinarianId = fx.Vet1.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 9, 45)
        });
        Assert.Equal(ServiceStatusCode.Conflict, conflictingUpdate.StatusCode);

        // Geçersiz durum geçişi: Pending -> Completed doğrudan yapılamaz!
        Assert.Equal(ServiceStatusCode.Conflict, (await fx.Service.CompleteAppointmentAsync(vet1, apptId)).StatusCode);

        // Geçerli geçişler: Pending -> Approved -> Completed
        Assert.True((await fx.Service.ApproveAppointmentAsync(vet1, apptId)).Succeeded);

        // Onaylanmış randevu artık doğrudan düzenlenemez.
        var editApproved = await fx.Service.UpdateAppointmentAsync(memberA, apptId, new UpdateAppointmentRequest
        {
            VeterinarianId = fx.Vet1.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 11, 0)
        });
        Assert.Equal(ServiceStatusCode.Conflict, editApproved.StatusCode);

        Assert.True((await fx.Service.CompleteAppointmentAsync(vet1, apptId)).Succeeded);

        // Terminal durum (Completed) yeniden etkinleştirilemez veya iptal edilemez!
        Assert.Equal(ServiceStatusCode.Conflict, (await fx.Service.ApproveAppointmentAsync(admin, apptId)).StatusCode);
        Assert.Equal(ServiceStatusCode.Conflict, (await fx.Service.CancelAppointmentAsync(admin, apptId, "Gec")).StatusCode);

        // Güvenli silme politikası:
        // - Member veya Vet silemez (Forbidden).
        Assert.Equal(ServiceStatusCode.Forbidden, (await fx.Service.DeleteAppointmentAsync(memberA, secondAppt.Data!.Id)).StatusCode);
        Assert.Equal(ServiceStatusCode.Forbidden, (await fx.Service.DeleteAppointmentAsync(vet1, secondAppt.Data.Id)).StatusCode);
        // - Admin dahi Completed (tıbbi geçmiş) kaydı fiziksel olarak silemez (Conflict).
        Assert.Equal(ServiceStatusCode.Conflict, (await fx.Service.DeleteAppointmentAsync(admin, apptId)).StatusCode);
        // - Admin tıbbi notu olmayan Pending kaydı silebilir.
        Assert.True((await fx.Service.DeleteAppointmentAsync(admin, secondAppt.Data.Id)).Succeeded);
    }

    [Fact]
    public async Task GetAvailableSlots_Calculates15MinGridExcludingBookedAndPastSlots()
    {
        // Saat 09:20 yerel saat (06:20 UTC) -> 09:00 ve 09:15 geçmiş sayılmalı; ilk uygun 09:30!
        await using var fx = await CreateFixtureAsync(new DateTimeOffset(2026, 12, 7, 6, 20, 0, TimeSpan.Zero));
        var memberA = TestFixture.Principal(fx.MemberAUser.Id, AppRoles.Member);

        // Vet1 için 10:00–10:30 (Pending) randevusu oluşturuyoruz.
        var booked = await fx.Service.CreateAppointmentAsync(memberA, new CreateAppointmentRequest
        {
            PetId = fx.PetA.Id,
            VeterinarianId = fx.Vet1.Id,
            ServiceId = fx.ExamService.Id,
            StartTimeUtc = fx.LocalToUtc(fx.Monday, 10, 0)
        });
        Assert.True(booked.Succeeded);

        var slotsResult = await fx.Service.GetAvailableSlotsAsync(new AvailableSlotQuery
        {
            ServiceId = fx.ExamService.Id,
            Date = fx.Monday,
            VeterinarianId = fx.Vet1.Id
        });

        Assert.True(slotsResult.Succeeded);
        var vet1Slots = Assert.Single(slotsResult.Data!);
        var startTimes = vet1Slots.Slots.Select(s => s.StartTimeLocal).ToList();

        // 09:00, 09:15 geçmiş -> yok.
        Assert.DoesNotContain(new TimeOnly(9, 0), startTimes);
        Assert.DoesNotContain(new TimeOnly(9, 15), startTimes);

        // 09:30–10:00 ardışık -> mevcut!
        Assert.Contains(new TimeOnly(9, 30), startTimes);

        // 09:45–10:15, 10:00–10:30, 10:15–10:45 çakışır -> yok!
        Assert.DoesNotContain(new TimeOnly(9, 45), startTimes);
        Assert.DoesNotContain(new TimeOnly(10, 0), startTimes);
        Assert.DoesNotContain(new TimeOnly(10, 15), startTimes);

        // 10:30–11:00 ardışık -> mevcut!
        Assert.Contains(new TimeOnly(10, 30), startTimes);

        // 11:30–12:00 sığar -> mevcut; 11:45–12:15 müsaitlik sınırını aşar -> yok!
        Assert.Contains(new TimeOnly(11, 30), startTimes);
        Assert.DoesNotContain(new TimeOnly(11, 45), startTimes);
    }
}
