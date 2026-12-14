using System.Data.Common;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Security;
using VetConnect.Web.Services;
using VetConnect.Web.ViewModels.Clinic;
using VetConnect.Web.ViewModels.Vaccination;
using VetConnect.Web.ViewModels.Veterinarian;

namespace VetConnect.Tests;

// Gerçek dosya tabanlı SQLite ve ayrı bağlantılarla 6 kritik eş zamanlılık senaryosunu
// (hem deterministik interceptor senkronizasyonuyla hem 10 turlu paralel yükle) doğrular.
public sealed class ScheduleConcurrencyIntegrityTests
{
    private const int Rounds = 10;

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    // Deterministik TOCTOU / lock-upgrade kanıtı için ilk eşleşen SELECT sorgusundan hemen sonra
    // işlemi sinyal gelene kadar bekleten EF Core komut kesicisidir.
    private sealed class PauseAfterFirstMatchingSelectInterceptor(
        string sqlContains,
        TaskCompletionSource selectDone,
        Task resumeSignal) : DbCommandInterceptor
    {
        private int _triggered;

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains(sqlContains, StringComparison.OrdinalIgnoreCase) &&
                Interlocked.CompareExchange(ref _triggered, 1, 0) == 0)
            {
                selectDone.TrySetResult();
                await resumeSignal.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            }

            return result;
        }
    }

    private static ClaimsPrincipal Principal(string userId, params string[] roles)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId) };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
    }

    private static DateOnly NextMondayFromNow()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3));
        var delta = ((int)DayOfWeek.Monday - (int)today.DayOfWeek + 7) % 7;
        return today.AddDays(delta == 0 ? 7 : delta);
    }

    private sealed record SeedData(
        int ClinicId,
        int ServiceId,
        int VetId,
        int AvailabilityId,
        int PetId,
        string AdminId,
        string MemberId,
        string VetUserId,
        DateOnly Monday,
        DateTime SlotStartUtc);

    private static async Task<SeedData> SeedFreshDatabaseAsync(string connectionString)
    {
        await using var db = CreateDb(connectionString);
        await db.Database.MigrateAsync();

        var admin = new ApplicationUser { Id = "admin-1", UserName = "admin@test.local", NormalizedUserName = "ADMIN@TEST.LOCAL", Email = "admin@test.local", NormalizedEmail = "ADMIN@TEST.LOCAL", FullName = "Test Admin", IsActive = true };
        var member = new ApplicationUser { Id = "member-1", UserName = "member@test.local", NormalizedUserName = "MEMBER@TEST.LOCAL", Email = "member@test.local", NormalizedEmail = "MEMBER@TEST.LOCAL", FullName = "Test Member", IsActive = true };
        var vetUser = new ApplicationUser { Id = "vet-1", UserName = "vet@test.local", NormalizedUserName = "VET@TEST.LOCAL", Email = "vet@test.local", NormalizedEmail = "VET@TEST.LOCAL", FullName = "Dr. Test Vet", IsActive = true };

        var roleVet = new IdentityRole { Id = "role-vet", Name = AppRoles.Veterinarian, NormalizedName = AppRoles.Veterinarian.ToUpperInvariant() };
        var roleAdmin = new IdentityRole { Id = "role-admin", Name = AppRoles.Admin, NormalizedName = AppRoles.Admin.ToUpperInvariant() };
        var roleMember = new IdentityRole { Id = "role-member", Name = AppRoles.Member, NormalizedName = AppRoles.Member.ToUpperInvariant() };

        db.Roles.AddRange(roleAdmin, roleVet, roleMember);
        db.Users.AddRange(admin, member, vetUser);
        db.UserRoles.AddRange(
            new IdentityUserRole<string> { UserId = admin.Id, RoleId = roleAdmin.Id },
            new IdentityUserRole<string> { UserId = vetUser.Id, RoleId = roleVet.Id },
            new IdentityUserRole<string> { UserId = member.Id, RoleId = roleMember.Id });

        var clinic = new Clinic
        {
            Name = "Eszamanlilik Klinigi",
            Address = "Serdivan, Sakarya",
            Phone = "0264 555 00 00",
            TimeZoneId = "Europe/Istanbul",
            IsActive = true
        };
        db.Clinics.Add(clinic);

        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            db.ClinicWorkingHours.Add(new ClinicWorkingHour
            {
                Clinic = clinic,
                DayOfWeek = day,
                IsClosed = day == DayOfWeek.Sunday,
                OpenTime = day == DayOfWeek.Sunday ? null : new TimeOnly(9, 0),
                CloseTime = day == DayOfWeek.Sunday ? null : new TimeOnly(18, 0)
            });
        }

        var service = new Service
        {
            Clinic = clinic,
            Name = "Genel Muayene",
            DurationMinutes = 30,
            Price = 500m,
            IsActive = true
        };
        var vet = new Veterinarian
        {
            User = vetUser,
            Clinic = clinic,
            LicenseNumber = "CONC-VET-001",
            Title = "Vet. Hek.",
            IsActive = true
        };
        var availability = new VeterinarianAvailability
        {
            Veterinarian = vet,
            DayOfWeek = DayOfWeek.Monday,
            StartTime = new TimeOnly(9, 0),
            EndTime = new TimeOnly(17, 0),
            IsAvailable = true
        };
        var pet = new Pet
        {
            Owner = member,
            Name = "Boncuk",
            Species = "Kedi",
            IsActive = true
        };

        db.AddRange(
            service,
            vet,
            new VeterinarianService { Veterinarian = vet, Service = service },
            availability,
            pet);

        await db.SaveChangesAsync();

        var monday = NextMondayFromNow();
        var tz = AppointmentService.ResolveClinicTimeZone("Europe/Istanbul");
        var slotUtc = AppointmentService.ConvertClinicLocalToUtc(monday, new TimeOnly(9, 0), tz);

        return new SeedData(clinic.Id, service.Id, vet.Id, availability.Id, pet.Id, admin.Id, member.Id, vetUser.Id, monday, slotUtc);
    }

    private static ApplicationDbContext CreateDb(string connectionString, params IInterceptor[] interceptors)
    {
        var builder = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connectionString);
        if (interceptors.Length > 0)
        {
            builder.AddInterceptors(interceptors);
        }

        return new ApplicationDbContext(builder.Options);
    }

    private static AppointmentService CreateAppointmentService(ApplicationDbContext db)
    {
        return new AppointmentService(
            db,
            new ResourceOwnershipService(db),
            new FixedTimeProvider(DateTimeOffset.UtcNow),
            Options.Create(new AppointmentSchedulingOptions()),
            NullLogger<AppointmentService>.Instance);
    }

    private static void CleanupDb(string path)
    {
        SqliteConnection.ClearAllPools();
        foreach (var candidate in new[] { path, $"{path}-wal", $"{path}-shm" })
        {
            if (File.Exists(candidate))
            {
                try { File.Delete(candidate); } catch { }
            }
        }
    }

    // Deterministik kanıt testi: İki eş zamanlı CreateAvailabilityAsync işlemi aynı Salı vardiyası
    // için SELECT sonrası kesiştiğinde SQLite DEFERRED lock-upgrade SQLITE_BUSY deadlock'u üretmemeli,
    // tam 1 başarılı ve 1 Conflict sonucu dönmelidir.
    [Fact]
    public async Task DeterministicRace_TwoOverlappingAvailabilities_SerializesWithoutLockUpgradeDeadlock()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"vc_det_s4_{Guid.NewGuid():N}.db");
        var cs = $"Data Source={dbPath};Foreign Keys=True";
        try
        {
            var seed = await SeedFreshDatabaseAsync(cs);
            var t1Selected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var t1Resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var task1 = Task.Run(async () =>
            {
                await using var db = CreateDb(cs, new PauseAfterFirstMatchingSelectInterceptor("VeterinarianAvailabilities", t1Selected, t1Resume.Task));
                var avSvc = new VeterinarianAvailabilityService(db, new ResourceOwnershipService(db));
                return await avSvc.CreateAvailabilityAsync(
                    Principal(seed.AdminId, AppRoles.Admin),
                    seed.VetId,
                    new VeterinarianAvailabilityViewModel
                    {
                        DayOfWeek = DayOfWeek.Tuesday,
                        StartTime = new TimeOnly(9, 0),
                        EndTime = new TimeOnly(12, 0),
                        IsAvailable = true
                    });
            });

            await t1Selected.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var task2 = Task.Run(async () =>
            {
                await using var db = CreateDb(cs);
                var avSvc = new VeterinarianAvailabilityService(db, new ResourceOwnershipService(db));
                return await avSvc.CreateAvailabilityAsync(
                    Principal(seed.AdminId, AppRoles.Admin),
                    seed.VetId,
                    new VeterinarianAvailabilityViewModel
                    {
                        DayOfWeek = DayOfWeek.Tuesday,
                        StartTime = new TimeOnly(11, 0),
                        EndTime = new TimeOnly(14, 0),
                        IsAvailable = true
                    });
            });

            // Task 2'nin veritabanına ulaşması için kısa bekleme, ardından Task 1 serbest bırakılır.
            await Task.Delay(150);
            t1Resume.TrySetResult();

            var r1 = await task1;
            var r2 = await task2;

            Assert.Equal(1, new[] { r1, r2 }.Count(r => r.Succeeded));
            Assert.Equal(1, new[] { r1, r2 }.Count(r => !r.Succeeded && r.StatusCode == ServiceStatusCode.Conflict));
        }
        finally
        {
            CleanupDb(dbPath);
        }
    }

    // Deterministik kanıt testi: UpdateAvailabilityAsync (daraltma) randevu kontrolü yaptıktan hemen
    // sonra CreateAppointmentAsync aynı 09:00 slotuna randevu eklemeye çalıştığında lock-upgrade
    // çökmesi veya TOCTOU ihlali oluşmamalıdır.
    [Fact]
    public async Task DeterministicRace_NarrowAvailabilityVsBooking_SerializesWithoutDeadlockOrViolation()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"vc_det_s1_{Guid.NewGuid():N}.db");
        var cs = $"Data Source={dbPath};Foreign Keys=True";
        try
        {
            var seed = await SeedFreshDatabaseAsync(cs);
            var narrowSelectedAppts = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var narrowResume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var narrowTask = Task.Run(async () =>
            {
                await using var db = CreateDb(cs, new PauseAfterFirstMatchingSelectInterceptor("Appointments", narrowSelectedAppts, narrowResume.Task));
                var avSvc = new VeterinarianAvailabilityService(db, new ResourceOwnershipService(db));
                return await avSvc.UpdateAvailabilityAsync(
                    Principal(seed.AdminId, AppRoles.Admin),
                    seed.VetId,
                    seed.AvailabilityId,
                    new VeterinarianAvailabilityViewModel
                    {
                        DayOfWeek = DayOfWeek.Monday,
                        StartTime = new TimeOnly(11, 0),
                        EndTime = new TimeOnly(17, 0),
                        IsAvailable = true
                    });
            });

            await narrowSelectedAppts.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var bookTask = Task.Run(async () =>
            {
                await using var db = CreateDb(cs);
                var apptSvc = CreateAppointmentService(db);
                return await apptSvc.CreateAppointmentAsync(
                    Principal(seed.MemberId, AppRoles.Member),
                    new CreateAppointmentRequest
                    {
                        PetId = seed.PetId,
                        VeterinarianId = seed.VetId,
                        ServiceId = seed.ServiceId,
                        StartTimeUtc = seed.SlotStartUtc
                    });
            });

            await Task.Delay(150);
            narrowResume.TrySetResult();

            var narrowRes = await narrowTask;
            var bookRes = await bookTask;

            Assert.False(narrowRes.Succeeded && bookRes.Succeeded);
            Assert.True(narrowRes.Succeeded || bookRes.Succeeded);
        }
        finally
        {
            CleanupDb(dbPath);
        }
    }

    // Senaryo 1 (10 Tur): Üye 09:00'a randevu alırken yönetici aynı vardiyayı 11:00-17:00'a daraltır.
    [Fact]
    public async Task Scenario1_BookingVsNarrowingAvailability_TenRounds_NeverViolatesInvariantOrThrowsBusy()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var dbPath = Path.Combine(Path.GetTempPath(), $"vc_race_s1_{Guid.NewGuid():N}.db");
            var cs = $"Data Source={dbPath};Foreign Keys=True";
            try
            {
                var seed = await SeedFreshDatabaseAsync(cs);
                using var gate = new ManualResetEventSlim(false);
                var ready = 0;

                var bookTask = Task.Run(async () =>
                {
                    await using var db = CreateDb(cs);
                    var svc = CreateAppointmentService(db);
                    if (Interlocked.Increment(ref ready) == 2) gate.Set();
                    gate.Wait();
                    return await svc.CreateAppointmentAsync(
                        Principal(seed.MemberId, AppRoles.Member),
                        new CreateAppointmentRequest
                        {
                            PetId = seed.PetId,
                            VeterinarianId = seed.VetId,
                            ServiceId = seed.ServiceId,
                            StartTimeUtc = seed.SlotStartUtc
                        });
                });

                var narrowTask = Task.Run(async () =>
                {
                    await using var db = CreateDb(cs);
                    var avSvc = new VeterinarianAvailabilityService(db, new ResourceOwnershipService(db));
                    if (Interlocked.Increment(ref ready) == 2) gate.Set();
                    gate.Wait();
                    return await avSvc.UpdateAvailabilityAsync(
                        Principal(seed.AdminId, AppRoles.Admin),
                        seed.VetId,
                        seed.AvailabilityId,
                        new VeterinarianAvailabilityViewModel
                        {
                            DayOfWeek = DayOfWeek.Monday,
                            StartTime = new TimeOnly(11, 0),
                            EndTime = new TimeOnly(17, 0),
                            IsAvailable = true
                        });
                });

                var bookRes = await bookTask;
                var narrowRes = await narrowTask;

                Assert.False(bookRes.Succeeded && narrowRes.Succeeded,
                    $"Tur {round + 1}: Hem 09:00 randevusu hem 11:00-17:00 daraltması başarılı oldu!");

                await using var verifyDb = CreateDb(cs);
                var apptCount = await verifyDb.Appointments.CountAsync();
                var av = await verifyDb.VeterinarianAvailabilities.SingleAsync(a => a.Id == seed.AvailabilityId);
                Assert.False(apptCount > 0 && av.StartTime > new TimeOnly(9, 0));
            }
            finally
            {
                CleanupDb(dbPath);
            }
        }
    }

    // Senaryo 2 (10 Tur): Üye 09:00'a randevu alırken yönetici ilgili vardiyayı siler.
    [Fact]
    public async Task Scenario2_BookingVsDeletingAvailability_TenRounds_NeverViolatesInvariantOrThrowsBusy()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var dbPath = Path.Combine(Path.GetTempPath(), $"vc_race_s2_{Guid.NewGuid():N}.db");
            var cs = $"Data Source={dbPath};Foreign Keys=True";
            try
            {
                var seed = await SeedFreshDatabaseAsync(cs);
                using var gate = new ManualResetEventSlim(false);
                var ready = 0;

                var bookTask = Task.Run(async () =>
                {
                    await using var db = CreateDb(cs);
                    var svc = CreateAppointmentService(db);
                    if (Interlocked.Increment(ref ready) == 2) gate.Set();
                    gate.Wait();
                    return await svc.CreateAppointmentAsync(
                        Principal(seed.MemberId, AppRoles.Member),
                        new CreateAppointmentRequest
                        {
                            PetId = seed.PetId,
                            VeterinarianId = seed.VetId,
                            ServiceId = seed.ServiceId,
                            StartTimeUtc = seed.SlotStartUtc
                        });
                });

                var deleteTask = Task.Run(async () =>
                {
                    await using var db = CreateDb(cs);
                    var avSvc = new VeterinarianAvailabilityService(db, new ResourceOwnershipService(db));
                    if (Interlocked.Increment(ref ready) == 2) gate.Set();
                    gate.Wait();
                    return await avSvc.DeleteAvailabilityAsync(
                        Principal(seed.AdminId, AppRoles.Admin),
                        seed.VetId,
                        seed.AvailabilityId);
                });

                var bookRes = await bookTask;
                var deleteRes = await deleteTask;

                Assert.False(bookRes.Succeeded && deleteRes.Succeeded);
                await using var verifyDb = CreateDb(cs);
                var apptCount = await verifyDb.Appointments.CountAsync();
                var avCount = await verifyDb.VeterinarianAvailabilities.CountAsync();
                Assert.False(apptCount > 0 && avCount == 0);
            }
            finally
            {
                CleanupDb(dbPath);
            }
        }
    }

    // Senaryo 3 (10 Tur): Üye randevu alırken yönetici veteriner-hizmet eşleştirmesini kaldırır.
    [Fact]
    public async Task Scenario3_BookingVsRemovingVetService_TenRounds_NeverViolatesInvariantOrThrowsBusy()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var dbPath = Path.Combine(Path.GetTempPath(), $"vc_race_s3_{Guid.NewGuid():N}.db");
            var cs = $"Data Source={dbPath};Foreign Keys=True";
            try
            {
                var seed = await SeedFreshDatabaseAsync(cs);
                using var gate = new ManualResetEventSlim(false);
                var ready = 0;

                var bookTask = Task.Run(async () =>
                {
                    await using var db = CreateDb(cs);
                    var svc = CreateAppointmentService(db);
                    if (Interlocked.Increment(ref ready) == 2) gate.Set();
                    gate.Wait();
                    return await svc.CreateAppointmentAsync(
                        Principal(seed.MemberId, AppRoles.Member),
                        new CreateAppointmentRequest
                        {
                            PetId = seed.PetId,
                            VeterinarianId = seed.VetId,
                            ServiceId = seed.ServiceId,
                            StartTimeUtc = seed.SlotStartUtc
                        });
                });

                var removeSvcTask = Task.Run(() =>
                {
                    using var db = CreateDb(cs);
                    var vetSvc = new VeterinarianManagementService(db, new ResourceOwnershipService(db));
                    if (Interlocked.Increment(ref ready) == 2) gate.Set();
                    gate.Wait();
                    return vetSvc.UpdateServiceAssignments(
                        Principal(seed.AdminId, AppRoles.Admin),
                        seed.VetId,
                        []);
                });

                var bookRes = await bookTask;
                var removeRes = await removeSvcTask;

                Assert.False(bookRes.Succeeded && removeRes.Succeeded);
                await using var verifyDb = CreateDb(cs);
                var apptCount = await verifyDb.Appointments.CountAsync();
                var linkCount = await verifyDb.VeterinarianServices.CountAsync();
                Assert.False(apptCount > 0 && linkCount == 0);
            }
            finally
            {
                CleanupDb(dbPath);
            }
        }
    }

    // Senaryo 4 (10 Tur): İki eş zamanlı yönetim isteği çakışan vardiyalar oluşturmaya çalışır.
    [Fact]
    public async Task Scenario4_ConcurrentOverlappingAvailabilities_TenRounds_AllowsAtMostOne()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var dbPath = Path.Combine(Path.GetTempPath(), $"vc_race_s4_{Guid.NewGuid():N}.db");
            var cs = $"Data Source={dbPath};Foreign Keys=True";
            try
            {
                var seed = await SeedFreshDatabaseAsync(cs);
                using var gate = new ManualResetEventSlim(false);
                var ready = 0;

                Task<ServiceResult> CreateShift(TimeOnly start, TimeOnly end) => Task.Run(async () =>
                {
                    await using var db = CreateDb(cs);
                    var avSvc = new VeterinarianAvailabilityService(db, new ResourceOwnershipService(db));
                    if (Interlocked.Increment(ref ready) == 2) gate.Set();
                    gate.Wait();
                    return await avSvc.CreateAvailabilityAsync(
                        Principal(seed.AdminId, AppRoles.Admin),
                        seed.VetId,
                        new VeterinarianAvailabilityViewModel
                        {
                            DayOfWeek = DayOfWeek.Tuesday,
                            StartTime = start,
                            EndTime = end,
                            IsAvailable = true
                        });
                });

                var t1 = CreateShift(new TimeOnly(9, 0), new TimeOnly(12, 0));
                var t2 = CreateShift(new TimeOnly(11, 0), new TimeOnly(14, 0));
                var results = await Task.WhenAll(t1, t2);

                Assert.Equal(1, results.Count(r => r.Succeeded));
                Assert.Equal(1, results.Count(r => !r.Succeeded && r.StatusCode == ServiceStatusCode.Conflict));

                await using var verifyDb = CreateDb(cs);
                var tuesdayShifts = await verifyDb.VeterinarianAvailabilities
                    .Where(a => a.VeterinarianId == seed.VetId && a.DayOfWeek == DayOfWeek.Tuesday)
                    .ToListAsync();
                Assert.Single(tuesdayShifts);
            }
            finally
            {
                CleanupDb(dbPath);
            }
        }
    }

    // Dış bağlantı SQLite yazma kilidini tutarken yoğun kilitlenme (SQLITE_BUSY) oluşsa bile
    // servis kontrolsüz SqliteException (HTTP 500) fırlatmamalı, tutarlı 409 Conflict dönmelidir.
    [Fact]
    public async Task SqliteBusyContention_ExternalWriteLock_ReturnsConflictInsteadOfUnhandledException()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"vc_busy_{Guid.NewGuid():N}.db");
        var cs = $"Data Source={dbPath};Foreign Keys=True";
        try
        {
            var seed = await SeedFreshDatabaseAsync(cs);

            // Harici bağlantı BEGIN IMMEDIATE ile yazma kilidini açık tutar.
            await using var blockerConn = new SqliteConnection(cs);
            await blockerConn.OpenAsync();
            await using var blockerTx = blockerConn.BeginTransaction(System.Data.IsolationLevel.Serializable, deferred: false);

            await using var db = CreateDb(cs);
            var busyResult = await SqliteWriteTransactionHelper.ExecuteAsync(
                db,
                _ => Task.FromResult(ServiceResult.Success()),
                busyTimeoutMs: 50,
                maxAttempts: 2);

            Assert.False(busyResult.Succeeded);
            Assert.Equal(ServiceStatusCode.Conflict, busyResult.StatusCode);

            await blockerTx.RollbackAsync();
        }
        finally
        {
            CleanupDb(dbPath);
        }
    }

    // Senaryo 6B: Dış bağlantı SQLite yazma kilidini tutarken ClinicService.UpdateWorkingHours
    // çağrıldığında kontrolsüz SqliteException (HTTP 500) yerine mevcut ValidationException
    // sözleşmesi korunarak kullanıcı dostu Türkçe hata üretilmelidir.
    [Fact]
    public async Task Scenario6B_ClinicWorkingHours_UnderExternalWriteLock_ThrowsValidationInsteadOfUnhandledSqliteException()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"vc_clinic_busy_{Guid.NewGuid():N}.db");
        var cs = $"Data Source={dbPath};Foreign Keys=True;Default Timeout=1";
        try
        {
            _ = await SeedFreshDatabaseAsync(cs);

            var hoursModel = new ClinicWorkingHoursEditViewModel();
            foreach (var day in Enum.GetValues<DayOfWeek>())
            {
                hoursModel.WorkingHours.Add(new ClinicWorkingHourEditViewModel
                {
                    DayOfWeek = day,
                    IsClosed = day == DayOfWeek.Sunday,
                    OpenTime = day == DayOfWeek.Sunday ? null : new TimeOnly(9, 0),
                    CloseTime = day == DayOfWeek.Sunday ? null : new TimeOnly(18, 0)
                });
            }

            await using var blockerConn = new SqliteConnection(cs);
            await blockerConn.OpenAsync();
            await using var blockerTx = blockerConn.BeginTransaction(System.Data.IsolationLevel.Serializable, deferred: false);

            await using var db = CreateDb(cs);
            var clinicSvc = new ClinicService(db);

            var ex = Assert.Throws<System.ComponentModel.DataAnnotations.ValidationException>(
                () => clinicSvc.UpdateWorkingHours(hoursModel));
            Assert.Contains("yoğun", ex.Message, StringComparison.OrdinalIgnoreCase);

            await blockerTx.RollbackAsync();
        }
        finally
        {
            CleanupDb(dbPath);
        }
    }

    // Senaryo 5 (10 Tur): Üye randevu alırken yönetici veteriner hesabını pasifleştirir.
    [Fact]
    public async Task Scenario5_BookingVsDeactivatingVeterinarian_TenRounds_NoUnhandledSqliteException()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var dbPath = Path.Combine(Path.GetTempPath(), $"vc_race_s5_{Guid.NewGuid():N}.db");
            var cs = $"Data Source={dbPath};Foreign Keys=True";
            try
            {
                var seed = await SeedFreshDatabaseAsync(cs);
                using var gate = new ManualResetEventSlim(false);
                var ready = 0;

                var bookTask = Task.Run(async () =>
                {
                    await using var db = CreateDb(cs);
                    var svc = CreateAppointmentService(db);
                    if (Interlocked.Increment(ref ready) == 2) gate.Set();
                    gate.Wait();
                    return await svc.CreateAppointmentAsync(
                        Principal(seed.MemberId, AppRoles.Member),
                        new CreateAppointmentRequest
                        {
                            PetId = seed.PetId,
                            VeterinarianId = seed.VetId,
                            ServiceId = seed.ServiceId,
                            StartTimeUtc = seed.SlotStartUtc
                        });
                });

                var deactivateTask = Task.Run(async () =>
                {
                    await using var db = CreateDb(cs);
                    using var userStore = new UserStore<ApplicationUser, IdentityRole, ApplicationDbContext>(db);
                    using var roleStore = new RoleStore<IdentityRole, ApplicationDbContext>(db);
                    using var userManager = new UserManager<ApplicationUser>(
                        userStore, Options.Create(new IdentityOptions()), new PasswordHasher<ApplicationUser>(),
                        [], [], new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(), null!, NullLogger<UserManager<ApplicationUser>>.Instance);
                    using var roleManager = new RoleManager<IdentityRole>(
                        roleStore, [], new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(), NullLogger<RoleManager<IdentityRole>>.Instance);

                    var vetAccSvc = new VeterinarianAccountService(db, userManager, roleManager);
                    if (Interlocked.Increment(ref ready) == 2) gate.Set();
                    gate.Wait();
                    return await vetAccSvc.DeactivateVeterinarianAccountAsync(
                        Principal(seed.AdminId, AppRoles.Admin),
                        seed.VetId);
                });

                _ = await bookTask;
                var deactivateRes = await deactivateTask;
                Assert.True(deactivateRes.Succeeded);

                await using var verifyDb = CreateDb(cs);
                var vet = await verifyDb.Veterinarians.SingleAsync(v => v.Id == seed.VetId);
                Assert.False(vet.IsActive);
            }
            finally
            {
                CleanupDb(dbPath);
            }
        }
    }

    // Senaryo 6 (10 Tur): Üye randevu alırken yönetici klinik çalışma saatlerini günceller.
    [Fact]
    public async Task Scenario6_BookingVsUpdatingClinicHours_TenRounds_NoUnhandledSqliteException()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var dbPath = Path.Combine(Path.GetTempPath(), $"vc_race_s6_{Guid.NewGuid():N}.db");
            var cs = $"Data Source={dbPath};Foreign Keys=True";
            try
            {
                var seed = await SeedFreshDatabaseAsync(cs);
                using var gate = new ManualResetEventSlim(false);
                var ready = 0;

                var hoursModel = new ClinicWorkingHoursEditViewModel();
                foreach (var day in Enum.GetValues<DayOfWeek>())
                {
                    hoursModel.WorkingHours.Add(new ClinicWorkingHourEditViewModel
                    {
                        DayOfWeek = day,
                        IsClosed = day == DayOfWeek.Sunday,
                        OpenTime = day == DayOfWeek.Sunday ? null : (day == DayOfWeek.Tuesday ? new TimeOnly(10, 0) : new TimeOnly(9, 0)),
                        CloseTime = day == DayOfWeek.Sunday ? null : new TimeOnly(18, 0)
                    });
                }

                var bookTask = Task.Run(async () =>
                {
                    await using var db = CreateDb(cs);
                    var svc = CreateAppointmentService(db);
                    if (Interlocked.Increment(ref ready) == 2) gate.Set();
                    gate.Wait();
                    return await svc.CreateAppointmentAsync(
                        Principal(seed.MemberId, AppRoles.Member),
                        new CreateAppointmentRequest
                        {
                            PetId = seed.PetId,
                            VeterinarianId = seed.VetId,
                            ServiceId = seed.ServiceId,
                            StartTimeUtc = seed.SlotStartUtc
                        });
                });

                var clinicHoursTask = Task.Run(() =>
                {
                    using var db = CreateDb(cs);
                    var clinicSvc = new ClinicService(db);
                    if (Interlocked.Increment(ref ready) == 2) gate.Set();
                    gate.Wait();
                    return clinicSvc.UpdateWorkingHours(hoursModel);
                });

                var bookRes = await bookTask;
                var clinicUpdated = await clinicHoursTask;
                Assert.True(bookRes.Succeeded, $"Tur {round + 1}: Randevu hatası: {bookRes.ErrorMessage}");
                Assert.True(clinicUpdated, $"Tur {round + 1}: Klinik çalışma saati güncellemesi başarısız oldu.");
            }
            finally
            {
                CleanupDb(dbPath);
            }
        }
    }

    private static UserManager<ApplicationUser> CreateUserManager(ApplicationDbContext db)
    {
        var userStore = new UserStore<ApplicationUser, IdentityRole, ApplicationDbContext>(db);
        return new UserManager<ApplicationUser>(
            userStore,
            Options.Create(new IdentityOptions()),
            new PasswordHasher<ApplicationUser>(),
            [],
            [],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            null!,
            NullLogger<UserManager<ApplicationUser>>.Instance);
    }

    // Senaryo 7 (Deterministik): Hayvan pasifleştirme ile aşı kaydı oluşturma aynı anda çalıştığında
    // kontrolsüz DbUpdateException / SqliteException oluşmamalı ve veri bütünlüğü korunmalıdır:
    // hayvan pasifleştirildikten sonra yeni aşı eklenemez (veya önce aşı başarılı olup sonra pasifleştirilir).
    [Fact]
    public async Task Scenario7_DeactivatePetVsCreateVaccination_Deterministic_NoUnhandledSqliteException()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"vc_race_s7_{Guid.NewGuid():N}.db");
        var cs = $"Data Source={dbPath};Foreign Keys=True;Default Timeout=2";
        try
        {
            var seed = await SeedFreshDatabaseAsync(cs);
            var selectDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var deactivateTask = Task.Run(async () =>
            {
                await using var db = CreateDb(cs, new PauseAfterFirstMatchingSelectInterceptor("FROM \"Appointments\"", selectDone, resume.Task));
                using var userManager = CreateUserManager(db);
                var petSvc = new PetManagementService(db, new ResourceOwnershipService(db), userManager);
                return await petSvc.DeactivatePetAsync(Principal(seed.MemberId, AppRoles.Member), seed.PetId);
            });

            await selectDone.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var vaccTask = Task.Run(async () =>
            {
                await using var db = CreateDb(cs);
                var vaccSvc = new VaccinationManagementService(db, new ResourceOwnershipService(db));
                return await vaccSvc.CreateVaccinationAsync(
                    Principal(seed.AdminId, AppRoles.Admin),
                    new VaccinationCreateViewModel
                    {
                        PetId = seed.PetId,
                        VeterinarianId = seed.VetId,
                        VaccineName = "Kuduz Es Zamanli",
                        AdministeredDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1))
                    });
            });

            await Task.Delay(150);
            resume.SetResult();

            var deactivateRes = await deactivateTask;
            var vaccRes = await vaccTask;

            // Kontrolsüz exception olmadan her iki sonuç da kontrollü ServiceResult olmalıdır.
            Assert.True(deactivateRes.Succeeded || deactivateRes.StatusCode == ServiceStatusCode.Conflict,
                $"Beklenmeyen pasifleştirme sonucu: {deactivateRes.StatusCode} - {deactivateRes.ErrorMessage}");
            Assert.True(
                vaccRes.Succeeded || vaccRes.StatusCode is ServiceStatusCode.ValidationError or ServiceStatusCode.Conflict,
                $"Beklenmeyen aşı sonucu: {vaccRes.StatusCode} - {vaccRes.ErrorMessage}");

            await using var verifyDb = CreateDb(cs);
            var pet = await verifyDb.Pets.SingleAsync(p => p.Id == seed.PetId);
            if (deactivateRes.Succeeded)
            {
                Assert.False(pet.IsActive);
            }
        }
        finally
        {
            CleanupDb(dbPath);
        }
    }

    // Senaryo 8 (Deterministik): Üye hayvanını pasifleştirirken aynı anda randevu oluşturulursa
    // kontrolsüz SQLite lock-upgrade hatası oluşmamalı ve aktif randevusu bulunan hayvan
    // pasif duruma geçirilmemelidir.
    [Fact]
    public async Task Scenario8_DeactivatePetVsBookingAppointment_Deterministic_PreservesInvariant()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"vc_race_s8_{Guid.NewGuid():N}.db");
        var cs = $"Data Source={dbPath};Foreign Keys=True;Default Timeout=2";
        try
        {
            var seed = await SeedFreshDatabaseAsync(cs);
            var selectDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var deactivateTask = Task.Run(async () =>
            {
                await using var db = CreateDb(cs, new PauseAfterFirstMatchingSelectInterceptor("FROM \"Appointments\"", selectDone, resume.Task));
                using var userManager = CreateUserManager(db);
                var petSvc = new PetManagementService(db, new ResourceOwnershipService(db), userManager);
                return await petSvc.DeactivatePetAsync(Principal(seed.MemberId, AppRoles.Member), seed.PetId);
            });

            await selectDone.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var bookTask = Task.Run(async () =>
            {
                await using var db = CreateDb(cs);
                var apptSvc = CreateAppointmentService(db);
                return await apptSvc.CreateAppointmentAsync(
                    Principal(seed.MemberId, AppRoles.Member),
                    new CreateAppointmentRequest
                    {
                        PetId = seed.PetId,
                        VeterinarianId = seed.VetId,
                        ServiceId = seed.ServiceId,
                        StartTimeUtc = seed.SlotStartUtc
                    });
            });

            await Task.Delay(150);
            resume.SetResult();

            var deactivateRes = await deactivateTask;
            var bookRes = await bookTask;

            // Aynı hayvan için hem pasifleştirme hem aktif randevu aynı anda başarılı olamaz!
            Assert.False(deactivateRes.Succeeded && bookRes.Succeeded,
                "Veri bütünlüğü ihlali: Hem hayvan pasifleştirildi hem de aktif randevu oluşturuldu!");

            await using var verifyDb = CreateDb(cs);
            var pet = await verifyDb.Pets.SingleAsync(p => p.Id == seed.PetId);
            var activeApptCount = await verifyDb.Appointments.CountAsync(a => a.PetId == seed.PetId);
            Assert.False(!pet.IsActive && activeApptCount > 0,
                "Veri bütünlüğü ihlali: Pasif hayvanın aktif randevusu oluştu!");
        }
        finally
        {
            CleanupDb(dbPath);
        }
    }
}