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

// Gerçek dosya tabanlı SQLite veritabanı üzerinde, her görev için tamamen ayrı
// SqliteConnection ve ApplicationDbContext örnekleriyle eş zamanlı randevu
// oluşturma yarış koşulunu (TOCTOU race condition) tekrarlı olarak test eder.
public sealed class AppointmentConcurrencyTests
{
    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private static ClaimsPrincipal Principal(string userId, params string[] roles)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId) };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
    }

    [Fact]
    public async Task ConcurrentBooking_TwoSeparateDbContexts_TenRounds_AllowsExactlyOnePerRound()
    {
        const int rounds = 10;
        var tempDbPath = Path.Combine(Path.GetTempPath(), $"vetconnect_concurrency_{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={tempDbPath};Foreign Keys=True";
        var fixedNow = new DateTimeOffset(2026, 12, 7, 5, 0, 0, TimeSpan.Zero); // Pazartesi 08:00 TRT
        var clinicTz = AppointmentService.ResolveClinicTimeZone("Europe/Istanbul");

        try
        {
            var (vetId, serviceId, petIds, memberIds) = await SeedScenarioAsync(connectionString, memberCount: 2);

            for (var round = 0; round < rounds; round++)
            {
                // Her turda farklı bir 30 dakikalık zaman dilimini (09:00, 09:30, ..., 13:30) hedefliyoruz.
                var slotStartLocal = new TimeOnly(9, 0).AddMinutes(round * 30);
                var slotStartUtc = AppointmentService.ConvertClinicLocalToUtc(new DateOnly(2026, 12, 7), slotStartLocal, clinicTz);

                // İki görevin aynı anda veritabanı kapısına çarpması için senkronizasyon bariyeri kuruyoruz.
                using var startGate = new ManualResetEventSlim(false);
                var readyCount = 0;

                async Task<ServiceResult<AppointmentDetailsDto>> AttemptBookAsync(int idx)
                {
                    var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
                        .UseSqlite(connectionString)
                        .Options;

                    await using var isolatedDb = new ApplicationDbContext(dbOptions);
                    var service = new AppointmentService(
                        isolatedDb,
                        new ResourceOwnershipService(isolatedDb),
                        new FixedTimeProvider(fixedNow),
                        Options.Create(new AppointmentSchedulingOptions()),
                        NullLogger<AppointmentService>.Instance);

                    var actor = Principal(memberIds[idx], AppRoles.Member);
                    var request = new CreateAppointmentRequest
                    {
                        PetId = petIds[idx],
                        VeterinarianId = vetId,
                        ServiceId = serviceId,
                        StartTimeUtc = slotStartUtc,
                        OwnerNotes = $"Eszamanli tur {round + 1} - istek {idx + 1}"
                    };

                    if (Interlocked.Increment(ref readyCount) == 2)
                    {
                        startGate.Set();
                    }

                    startGate.Wait();
                    return await service.CreateAppointmentAsync(actor, request);
                }

                var task1 = Task.Run(() => AttemptBookAsync(0));
                var task2 = Task.Run(() => AttemptBookAsync(1));
                var results = await Task.WhenAll(task1, task2);

                var succeededCount = results.Count(r => r.Succeeded);
                var conflictCount = results.Count(r => !r.Succeeded && r.StatusCode == ServiceStatusCode.Conflict);

                Assert.Equal(1, succeededCount);
                Assert.Equal(1, conflictCount);

                // Veritabanında ilgili zaman aralığı için kesin olarak en fazla 1 aktif kayıt olmalıdır.
                var verifyOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
                    .UseSqlite(connectionString)
                    .Options;
                await using var verifyDb = new ApplicationDbContext(verifyOptions);
                var slotEndUtc = slotStartUtc.AddMinutes(30);
                var persistedCount = await verifyDb.Appointments
                    .AsNoTracking()
                    .CountAsync(a =>
                        a.VeterinarianId == vetId &&
                        (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Approved) &&
                        a.StartTimeUtc < slotEndUtc &&
                        a.EndTimeUtc > slotStartUtc);

                Assert.Equal(1, persistedCount);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(tempDbPath))
            {
                File.Delete(tempDbPath);
            }
        }
    }

    [Fact]
    public async Task ConcurrentBooking_FourParallelConnectionsSameSlot_AllowsExactlyOneBooking()
    {
        var tempDbPath = Path.Combine(Path.GetTempPath(), $"vetconnect_concurrency4_{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={tempDbPath};Foreign Keys=True";
        var fixedNow = new DateTimeOffset(2026, 12, 7, 5, 0, 0, TimeSpan.Zero);
        var clinicTz = AppointmentService.ResolveClinicTimeZone("Europe/Istanbul");

        try
        {
            var (vetId, serviceId, petIds, memberIds) = await SeedScenarioAsync(connectionString, memberCount: 4);
            var slotStartUtc = AppointmentService.ConvertClinicLocalToUtc(new DateOnly(2026, 12, 7), new TimeOnly(10, 0), clinicTz);

            using var startGate = new ManualResetEventSlim(false);
            var readyCount = 0;

            var tasks = Enumerable.Range(0, 4).Select(idx => Task.Run(async () =>
            {
                var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
                    .UseSqlite(connectionString)
                    .Options;

                await using var isolatedDb = new ApplicationDbContext(dbOptions);
                var service = new AppointmentService(
                    isolatedDb,
                    new ResourceOwnershipService(isolatedDb),
                    new FixedTimeProvider(fixedNow),
                    Options.Create(new AppointmentSchedulingOptions()),
                    NullLogger<AppointmentService>.Instance);

                if (Interlocked.Increment(ref readyCount) == 4)
                {
                    startGate.Set();
                }

                startGate.Wait();
                return await service.CreateAppointmentAsync(
                    Principal(memberIds[idx], AppRoles.Member),
                    new CreateAppointmentRequest
                    {
                        PetId = petIds[idx],
                        VeterinarianId = vetId,
                        ServiceId = serviceId,
                        StartTimeUtc = slotStartUtc
                    });
            })).ToArray();

            var results = await Task.WhenAll(tasks);

            Assert.Equal(1, results.Count(r => r.Succeeded));
            Assert.Equal(3, results.Count(r => !r.Succeeded && r.StatusCode == ServiceStatusCode.Conflict));

            var verifyOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite(connectionString)
                .Options;
            await using var verifyDb = new ApplicationDbContext(verifyOptions);
            Assert.Equal(1, await verifyDb.Appointments.CountAsync());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(tempDbPath))
            {
                File.Delete(tempDbPath);
            }
        }
    }

    private static async Task<(int VetId, int ServiceId, int[] PetIds, string[] MemberIds)> SeedScenarioAsync(
        string connectionString,
        int memberCount)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connectionString)
            .Options;

        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();

        var vetUser = new ApplicationUser
        {
            Id = "conc-vet-user",
            UserName = "conc-vet@local",
            Email = "conc-vet@local",
            FullName = "Dr. Eszamanli",
            IsActive = true
        };

        var clinic = new Clinic
        {
            Name = "Eszamanli Test Klinigi",
            Address = "Sakarya",
            Phone = "0264",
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
            Name = "Muayene",
            DurationMinutes = 30,
            Price = 500.00m,
            IsActive = true
        };

        var vet = new Veterinarian
        {
            User = vetUser,
            Clinic = clinic,
            LicenseNumber = "CONC-LIC-1",
            IsActive = true
        };

        var vetService = new VeterinarianService { Veterinarian = vet, Service = service };
        var availability = new VeterinarianAvailability
        {
            Veterinarian = vet,
            DayOfWeek = DayOfWeek.Monday,
            StartTime = new TimeOnly(9, 0),
            EndTime = new TimeOnly(17, 0),
            IsAvailable = true
        };

        db.AddRange(vetUser, clinic, workingHour, service, vet, vetService, availability);

        var memberIds = new string[memberCount];
        var pets = new Pet[memberCount];
        for (var i = 0; i < memberCount; i++)
        {
            var member = new ApplicationUser
            {
                Id = $"conc-member-{i}",
                UserName = $"conc-m{i}@local",
                Email = $"conc-m{i}@local",
                FullName = $"Uye {i}",
                IsActive = true
            };
            var pet = new Pet
            {
                Owner = member,
                Name = $"Pati {i}",
                Species = "Kedi",
                IsActive = true
            };
            memberIds[i] = member.Id;
            pets[i] = pet;
            db.AddRange(member, pet);
        }

        await db.SaveChangesAsync();
        return (vet.Id, service.Id, pets.Select(p => p.Id).ToArray(), memberIds);
    }
}
