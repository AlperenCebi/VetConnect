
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
using VetConnect.Web.ViewModels.Examination;

namespace VetConnect.Tests;

public class ExaminationManagementTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ApplicationDbContext _context;
    private readonly ExaminationManagementService _service;

    private readonly ClaimsPrincipal _admin;
    private readonly ClaimsPrincipal _member;
    private readonly ClaimsPrincipal _otherMember;
    private readonly ClaimsPrincipal _veterinarian;
    private readonly ClaimsPrincipal _otherVeterinarian;

    private readonly int _appointmentId;
    private readonly int _otherAppointmentId;

    public ExaminationManagementTests()
    {
        _connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        _connection.Open();

        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite(_connection)
                .Options;

        _context = new ApplicationDbContext(options);

        _context.Database.Migrate();

        var seedService = new ClinicSeedService(_context);
        seedService.Seed();

        var ownershipService =
            new ResourceOwnershipService(_context);

        var appointmentService = new AppointmentService(
            _context,
            ownershipService,
            TimeProvider.System,
            Options.Create(new AppointmentSchedulingOptions()),
            NullLogger<AppointmentService>.Instance);

        _service = new ExaminationManagementService(
            _context,
            ownershipService,
            appointmentService);

        // Test hesapları.
        var admin = CreateUser("admin");
        var member = CreateUser("member");
        var otherMember = CreateUser("other-member");
        var vetUser = CreateUser("vet");
        var otherVetUser = CreateUser("other-vet");

        _admin = CreateActor(admin.Id, AppRoles.Admin);

        _member = CreateActor(
            member.Id, AppRoles.Member);

        _otherMember = CreateActor(
            otherMember.Id, AppRoles.Member);

        _veterinarian = CreateActor(
            vetUser.Id, AppRoles.Veterinarian);

        _otherVeterinarian = CreateActor(
            otherVetUser.Id, AppRoles.Veterinarian);

        var clinic = _context.Clinics.Single();

        // Veteriner kayıtları.
        var veterinarian = new Veterinarian
        {
            UserId = vetUser.Id,
            ClinicId = clinic.Id,
            LicenseNumber = "VET-TEST-001",
            IsActive = true
        };

        var otherVeterinarian = new Veterinarian
        {
            UserId = otherVetUser.Id,
            ClinicId = clinic.Id,
            LicenseNumber = "VET-TEST-002",
            IsActive = true
        };

        _context.Veterinarians.AddRange(
            veterinarian, otherVeterinarian);

        // Evcil hayvan kayıtları.
        var pet = new Pet
        {
            OwnerId = member.Id,
            Name = "Boncuk",
            Species = "Kedi",
            IsActive = true
        };

        var otherPet = new Pet
        {
            OwnerId = otherMember.Id,
            Name = "Pamuk",
            Species = "Kedi",
            IsActive = true
        };

        _context.Pets.AddRange(pet, otherPet);

        // Hizmet kaydı.
        var service = new Service
        {
            ClinicId = clinic.Id,
            Name = "Test Muayene",
            DurationMinutes = 30,
            Price = 500m,
            IsActive = true
        };

        _context.Services.Add(service);

        _context.SaveChanges();

        _context.VeterinarianServices.AddRange(
            new VeterinarianService
            {
                VeterinarianId = veterinarian.Id,
                ServiceId = service.Id
            },
            new VeterinarianService
            {
                VeterinarianId = otherVeterinarian.Id,
                ServiceId = service.Id
            });

        // İki farklı üyeye ve veterinere ait randevular.
        var start = DateTime.UtcNow.AddDays(-1);

        var appointment = new Appointment
        {
            PetId = pet.Id,
            VeterinarianId = veterinarian.Id,
            ServiceId = service.Id,
            StartTimeUtc = start,
            EndTimeUtc = start.AddMinutes(30),
            ServiceDurationMinutesSnapshot = 30,
            ServicePriceSnapshot = 500m,
            Status = AppointmentStatus.Approved,
            OwnerNotes = "Genel kontrol talebi"
        };

        var otherAppointment = new Appointment
        {
            PetId = otherPet.Id,
            VeterinarianId = otherVeterinarian.Id,
            ServiceId = service.Id,
            StartTimeUtc = start,
            EndTimeUtc = start.AddMinutes(30),
            ServiceDurationMinutesSnapshot = 30,
            ServicePriceSnapshot = 500m,
            Status = AppointmentStatus.Completed
        };

        _context.Appointments.AddRange(
            appointment, otherAppointment);

        _context.SaveChanges();

        _appointmentId = appointment.Id;
        _otherAppointmentId = otherAppointment.Id;

        _context.ChangeTracker.Clear();
    }

    // Test kullanıcısı oluştur.
    private ApplicationUser CreateUser(string name)
    {
        var user = new ApplicationUser
        {
            UserName = name,
            NormalizedUserName = name.ToUpperInvariant(),
            Email = name + "@test.local",
            NormalizedEmail =
                (name + "@test.local").ToUpperInvariant(),
            FullName = name,
            IsActive = true
        };

        _context.Users.Add(user);

        _context.SaveChanges();

        return user;
    }

    // Test kullanıcısının oturum bilgileri.
    private ClaimsPrincipal CreateActor(
        string userId, string role)
    {
        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, userId),
            new Claim(ClaimTypes.Role, role)
        };

        return new ClaimsPrincipal(
            new ClaimsIdentity(claims, "Test"));
    }

    // Geçerli muayene formu.
    private async Task<ExaminationFormViewModel>
        CreateModelAsync(int appointmentId)
    {
        var appointment = await _context.Appointments
            .AsNoTracking()
            .SingleAsync(a => a.Id == appointmentId);

        return new ExaminationFormViewModel
        {
            ConcurrencyStamp = appointment.ConcurrencyStamp,
            ExaminationNotes = "Genel kontrol yapildi.",
            Diagnosis = "Saglik durumu iyi.",
            TreatmentPlan = "Rutin takip onerildi."
        };
    }

    // Güncel randevu kaydını veritabanından oku.
    private async Task<Appointment> GetAppointmentAsync(
        int appointmentId)
    {
        return await _context.Appointments
            .AsNoTracking()
            .SingleAsync(a => a.Id == appointmentId);
    }

    // TEST 1:
    // Atanmış veteriner muayene kaydedebilir.
    [Fact]
    public async Task SaveExamination_AssignedVeterinarianCanSave()
    {
        var editModel = await _service.GetEditModelAsync(
            _veterinarian, _appointmentId);

        Assert.NotNull(editModel);

        var model = await CreateModelAsync(
            _appointmentId);

        var result = await _service.SaveExaminationAsync(
            _veterinarian, _appointmentId, model);

        Assert.True(result.Succeeded);

        var saved = await GetAppointmentAsync(
            _appointmentId);

        Assert.Equal(
            model.ExaminationNotes, saved.ExaminationNotes);

        Assert.Equal(model.Diagnosis, saved.Diagnosis);

        Assert.Equal(
            model.TreatmentPlan, saved.TreatmentPlan);

        Assert.NotNull(saved.UpdatedAtUtc);

        Assert.NotEqual(
            model.ConcurrencyStamp, saved.ConcurrencyStamp);

        var details = await _service.GetExaminationByIdAsync(
            _veterinarian, _appointmentId);

        Assert.NotNull(details);
        Assert.True(details.HasExamination);
        Assert.True(details.CanEdit);
    }

    // TEST 2:
    // Admin ve Member düzenleme yapamaz.
    [Fact]
    public async Task SaveExamination_AdminAndMemberCannotEdit()
    {
        var model = await CreateModelAsync(
            _appointmentId);

        foreach (var actor in new[] { _admin, _member })
        {
            var details =
                await _service.GetExaminationByIdAsync(
                    actor, _appointmentId);

            Assert.NotNull(details);
            Assert.False(details.CanEdit);

            Assert.Null(await _service.GetEditModelAsync(
                actor, _appointmentId));

            var result = await _service.SaveExaminationAsync(
                actor, _appointmentId, model);

            Assert.False(result.Succeeded);

            Assert.Equal(
                ServiceStatusCode.Forbidden,
                result.StatusCode);
        }

        var saved = await GetAppointmentAsync(
            _appointmentId);

        Assert.Null(saved.ExaminationNotes);
        Assert.Null(saved.Diagnosis);
        Assert.Null(saved.TreatmentPlan);
    }

    // TEST 3:
    // Başka veterinerin muayenesine erişilemez.
    [Fact]
    public async Task Examination_OtherVeterinarianCannotAccess()
    {
        Assert.Null(
            await _service.GetExaminationByIdAsync(
                _otherVeterinarian, _appointmentId));

        Assert.Null(
            await _service.GetEditModelAsync(
                _otherVeterinarian, _appointmentId));

        var model = await CreateModelAsync(
            _appointmentId);

        var result = await _service.SaveExaminationAsync(
            _otherVeterinarian, _appointmentId, model);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Forbidden,
            result.StatusCode);

        var saved = await GetAppointmentAsync(
            _appointmentId);

        Assert.Null(saved.Diagnosis);
    }

    // TEST 4:
    // Listeleme rol ve kaynak sahipliğine göre çalışır.
    [Fact]
    public async Task GetExaminations_RespectsResourceOwnership()
    {
        var adminRecords =
            await _service.GetExaminationsAsync(_admin);

        Assert.Equal(2, adminRecords.Count);

        Assert.All(
            adminRecords, r => Assert.False(r.CanEdit));

        var memberRecords =
            await _service.GetExaminationsAsync(_member);

        Assert.Equal(
            _appointmentId,
            Assert.Single(memberRecords).AppointmentId);

        var vetRecords =
            await _service.GetExaminationsAsync(_veterinarian);

        var vetRecord = Assert.Single(vetRecords);

        Assert.Equal(
            _appointmentId, vetRecord.AppointmentId);

        Assert.True(vetRecord.CanEdit);

        var otherMemberRecords =
            await _service.GetExaminationsAsync(_otherMember);

        Assert.Equal(
            _otherAppointmentId,
            Assert.Single(otherMemberRecords).AppointmentId);

        Assert.Null(
            await _service.GetExaminationByIdAsync(
                _member, _otherAppointmentId));

        var otherAppointment = await GetAppointmentAsync(
            _otherAppointmentId);

        Assert.Empty(
            await _service.GetExaminationsAsync(
                _member, otherAppointment.PetId));

        var anonymous = new ClaimsPrincipal(
            new ClaimsIdentity());

        Assert.Empty(
            await _service.GetExaminationsAsync(anonymous));
    }

    // TEST 5:
    // Randevu durumuna göre düzenleme kontrolü.
    [Fact]
    public async Task SaveExamination_RequiresValidAppointmentStatus()
    {
        var invalidStatuses = new[]
        {
            AppointmentStatus.Pending,
            AppointmentStatus.Rejected,
            AppointmentStatus.Cancelled
        };

        foreach (var status in invalidStatuses)
        {
            var appointment = await _context.Appointments
                .SingleAsync(a => a.Id == _appointmentId);

            appointment.Status = status;

            await _context.SaveChangesAsync();

            _context.ChangeTracker.Clear();

            Assert.Null(
                await _service.GetEditModelAsync(
                    _veterinarian, _appointmentId));

            var model = await CreateModelAsync(
                _appointmentId);

            var result =
                await _service.SaveExaminationAsync(
                    _veterinarian, _appointmentId, model);

            Assert.False(result.Succeeded);

            Assert.Equal(
                ServiceStatusCode.Conflict,
                result.StatusCode);

            _context.ChangeTracker.Clear();
        }

        // Tamamlanmış randevu düzenlenebilmeli.
        var completedModel = await CreateModelAsync(
            _otherAppointmentId);

        var completedResult =
            await _service.SaveExaminationAsync(
                _otherVeterinarian,
                _otherAppointmentId,
                completedModel);

        Assert.True(completedResult.Succeeded);

        var saved = await GetAppointmentAsync(
            _otherAppointmentId);

        Assert.Equal(
            AppointmentStatus.Completed, saved.Status);

        Assert.Equal(
            completedModel.Diagnosis, saved.Diagnosis);
    }

    // TEST 6:
    // Geçersiz form bilgileri kabul edilmez.
    [Fact]
    public async Task SaveExamination_ValidatesForm()
    {
        var current = await GetAppointmentAsync(
            _appointmentId);

        var stamp = current.ConcurrencyStamp;

        var invalidModels = new[]
        {
            new ExaminationFormViewModel
            {
                ConcurrencyStamp = stamp,
                ExaminationNotes = new string('A', 2001)
            },
            new ExaminationFormViewModel
            {
                ConcurrencyStamp = stamp,
                Diagnosis = new string('A', 501)
            },
            new ExaminationFormViewModel
            {
                ConcurrencyStamp = stamp,
                TreatmentPlan = new string('A', 1001)
            },
            new ExaminationFormViewModel
            {
                ConcurrencyStamp = null,
                Diagnosis = "Test"
            },
            new ExaminationFormViewModel
            {
                ConcurrencyStamp = Guid.Empty,
                Diagnosis = "Test"
            }
        };

        foreach (var model in invalidModels)
        {
            var result =
                await _service.SaveExaminationAsync(
                    _veterinarian, _appointmentId, model);

            Assert.False(result.Succeeded);

            Assert.Equal(
                ServiceStatusCode.ValidationError,
                result.StatusCode);
        }

        var saved = await GetAppointmentAsync(
            _appointmentId);

        Assert.Null(saved.ExaminationNotes);
        Assert.Null(saved.Diagnosis);
        Assert.Null(saved.TreatmentPlan);

        // Tam sınırdaki geçerli değerler kabul edilmeli.
        var validModel = new ExaminationFormViewModel
        {
            ConcurrencyStamp = stamp,
            ExaminationNotes = new string('A', 2000),
            Diagnosis = new string('B', 500),
            TreatmentPlan = new string('C', 1000)
        };

        var validResult =
            await _service.SaveExaminationAsync(
                _veterinarian, _appointmentId, validModel);

        Assert.True(validResult.Succeeded);
    }

    // TEST 7:
    // Eski kayıt sürümü yeni bilgilerin üzerine yazamaz.
    [Fact]
    public async Task SaveExamination_RejectsStaleConcurrencyStamp()
    {
        var firstModel = await CreateModelAsync(
            _appointmentId);

        var secondModel = await CreateModelAsync(
            _appointmentId);

        Assert.Equal(
            firstModel.ConcurrencyStamp,
            secondModel.ConcurrencyStamp);

        firstModel.Diagnosis = "Birinci test kaydi";
        secondModel.Diagnosis = "Ikinci test kaydi";

        var firstResult =
            await _service.SaveExaminationAsync(
                _veterinarian, _appointmentId, firstModel);

        Assert.True(firstResult.Succeeded);

        _context.ChangeTracker.Clear();

        var secondResult =
            await _service.SaveExaminationAsync(
                _veterinarian, _appointmentId, secondModel);

        Assert.False(secondResult.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Conflict,
            secondResult.StatusCode);

        var saved = await GetAppointmentAsync(
            _appointmentId);

        Assert.Equal(
            "Birinci test kaydi", saved.Diagnosis);

        Assert.NotEqual(
            secondModel.ConcurrencyStamp,
            saved.ConcurrencyStamp);
    }

    // TEST 8:
    // Muayene kaydı diğer randevu bilgilerini değiştirmez.
    [Fact]
    public async Task SaveExamination_PreservesAppointmentData()
    {
        var original = await GetAppointmentAsync(
            _appointmentId);

        var other = await GetAppointmentAsync(
            _otherAppointmentId);

        var model = await CreateModelAsync(
            _appointmentId);

        // Formdan farklı randevu bilgileri gönder.
        model.AppointmentId = _otherAppointmentId;
        model.Status = AppointmentStatus.Cancelled;
        model.StartTimeLocal = DateTime.Now.AddYears(1);
        model.PetName = "Farkli hayvan";
        model.ServiceName = "Farkli hizmet";

        var result = await _service.SaveExaminationAsync(
            _veterinarian, _appointmentId, model);

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        var saved = await GetAppointmentAsync(
            _appointmentId);

        Assert.Equal(original.PetId, saved.PetId);

        Assert.Equal(
            original.VeterinarianId, saved.VeterinarianId);

        Assert.Equal(
            original.ServiceId, saved.ServiceId);

        Assert.Equal(
            original.StartTimeUtc, saved.StartTimeUtc);

        Assert.Equal(
            original.EndTimeUtc, saved.EndTimeUtc);

        Assert.Equal(
            original.ServicePriceSnapshot,
            saved.ServicePriceSnapshot);

        Assert.Equal(
            original.ServiceDurationMinutesSnapshot,
            saved.ServiceDurationMinutesSnapshot);

        Assert.Equal(original.Status, saved.Status);

        Assert.Equal(
            original.OwnerNotes, saved.OwnerNotes);

        Assert.Equal(
            original.CreatedAtUtc, saved.CreatedAtUtc);

        Assert.Equal(
            model.Diagnosis, saved.Diagnosis);

        var otherSaved = await GetAppointmentAsync(
            _otherAppointmentId);

        Assert.Equal(
            other.Diagnosis, otherSaved.Diagnosis);

        Assert.Equal(
            other.ConcurrencyStamp,
            otherSaved.ConcurrencyStamp);
    }

    // TEST 9:
    // Paralel muayene güncellemelerinde yalnızca
    // bir işlem başarılı olmalı, diğeri reddedilmelidir.
    [Fact]
    public async Task SaveExamination_ConcurrentUpdatesAllowOnlyOneSuccess()
    {
        var firstModel = await CreateModelAsync(_appointmentId);
        var secondModel = await CreateModelAsync(_appointmentId);

        firstModel.Diagnosis = "Birinci paralel kayit";
        secondModel.Diagnosis = "Ikinci paralel kayit";

        Assert.Equal(
            firstModel.ConcurrencyStamp,
            secondModel.ConcurrencyStamp);

        var directory = Path.Combine(
            Path.GetTempPath(),
            $"VetConnect-Examination-{Guid.NewGuid():N}");

        Directory.CreateDirectory(directory);

        var databasePath = Path.Combine(directory, "test.db");

        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            ForeignKeys = true,
            Pooling = false,
            DefaultTimeout = 5
        }.ToString();

        try
        {
            // Mevcut izole test veritabanının geçici kopyasını oluştur.
            await using (var backupConnection =
                new SqliteConnection(connectionString))
            {
                await backupConnection.OpenAsync();

                _connection.BackupDatabase(backupConnection);
            }

            var options =
                new DbContextOptionsBuilder<ApplicationDbContext>()
                    .UseSqlite(connectionString)
                    .Options;

            var startSignal = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            int readyCount = 0;

            async Task<ServiceResult> SaveAsync(
                ExaminationFormViewModel model)
            {
                // Her işlem kendi DbContext ve bağlantısını kullanır.
                await using var context =
                    new ApplicationDbContext(options);

                var ownershipService =
                    new ResourceOwnershipService(context);

                var appointmentService = new AppointmentService(
                    context,
                    ownershipService,
                    TimeProvider.System,
                    Options.Create(new AppointmentSchedulingOptions()),
                    NullLogger<AppointmentService>.Instance);

                var examinationService =
                    new ExaminationManagementService(
                        context,
                        ownershipService,
                        appointmentService);

                // İki işlem de hazır olduğunda kayıt işlemlerini başlat.
                if (Interlocked.Increment(ref readyCount) == 2)
                {
                    startSignal.TrySetResult(true);
                }

                await startSignal.Task.WaitAsync(
                    TimeSpan.FromSeconds(10));

                return await examinationService.SaveExaminationAsync(
                    _veterinarian,
                    _appointmentId,
                    model);
            }

            var firstTask = Task.Run(() => SaveAsync(firstModel));
            var secondTask = Task.Run(() => SaveAsync(secondModel));

            var results = await Task.WhenAll(
                firstTask, secondTask);

            Assert.Single(results, r => r.Succeeded);

            var failedResult = Assert.Single(
                results, r => !r.Succeeded);

            Assert.Equal(
                ServiceStatusCode.Conflict,
                failedResult.StatusCode);

            // Başarılı işlemin bilgileri veritabanında korunmalıdır.
            await using var verificationContext =
                new ApplicationDbContext(options);

            var saved = await verificationContext.Appointments
                .AsNoTracking()
                .SingleAsync(a => a.Id == _appointmentId);

            var successfulModel = results[0].Succeeded
                ? firstModel
                : secondModel;

            Assert.Equal(successfulModel.Diagnosis, saved.Diagnosis);

            Assert.NotEqual(
                firstModel.ConcurrencyStamp,
                saved.ConcurrencyStamp);

            Assert.Equal(
                AppointmentStatus.Approved,
                saved.Status);
        }
        finally
        {
            // Geçici test veritabanını temizle.
            Directory.Delete(directory, recursive: true);
        }
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }
}
