
using System.Security.Claims;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Security;
using VetConnect.Web.Services;
using VetConnect.Web.ViewModels.Veterinarian;

namespace VetConnect.Tests;

public class VeterinarianAvailabilityTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ApplicationDbContext _context;
    private readonly VeterinarianAvailabilityService _service;
    private readonly Veterinarian _veterinarian;
    private readonly ClaimsPrincipal _admin;
    private readonly Clinic _clinic;

    // Her test için bağımsız veritabanı oluşturma.
    public VeterinarianAvailabilityTests()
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

        _clinic = _context.Clinics.Single();

        _veterinarian = CreateVeterinarian(
            "Test Veteriner", "VET-001");

        _service = new VeterinarianAvailabilityService(
            _context,
            new ResourceOwnershipService(_context));

        _admin = CreateActor(AppRoles.Admin);
    }

    // Test veterineri oluşturma.
    private Veterinarian CreateVeterinarian(
        string name, string licenseNumber)
    {
        var user = new ApplicationUser
        {
            UserName = licenseNumber + "@test.local",
            Email = licenseNumber + "@test.local",
            FullName = name,
            IsActive = true
        };

        var veterinarian = new Veterinarian
        {
            User = user,
            ClinicId = _clinic.Id,
            LicenseNumber = licenseNumber,
            IsActive = true
        };

        _context.Veterinarians.Add(veterinarian);
        _context.SaveChanges();

        return veterinarian;
    }

    // Test kullanıcısı ve rol bilgileri.
    private ClaimsPrincipal CreateActor(
        string role, string userId = "test-user")
    {
        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, userId),
            new Claim(ClaimTypes.Role, role)
        };

        return new ClaimsPrincipal(
            new ClaimsIdentity(claims, "Test"));
    }

    // Müsaitlik formu oluşturma.
    private VeterinarianAvailabilityViewModel CreateModel(
        DayOfWeek day,
        int startHour,
        int endHour,
        bool isAvailable = true)
    {
        return new VeterinarianAvailabilityViewModel
        {
            DayOfWeek = day,
            StartTime = new TimeOnly(startHour, 0),
            EndTime = new TimeOnly(endHour, 0),
            IsAvailable = isAvailable
        };
    }

    // Test için geçerli müsaitlik kaydı oluşturma.
    private async Task<VeterinarianAvailability>
        CreateAvailabilityAsync()
    {
        var model = CreateModel(
            DayOfWeek.Monday, 9, 17);

        var result = await _service.CreateAvailabilityAsync(
            _admin, _veterinarian.Id, model);

        Assert.True(result.Succeeded);

        return await _context.VeterinarianAvailabilities
            .AsNoTracking()
            .SingleAsync(a =>
                a.VeterinarianId == _veterinarian.Id);
    }

    // Test için gelecekteki bir pazartesi günü
    // saat 11.00'de randevu oluşturma.
    private Appointment CreateAppointment(
        AppointmentStatus status)
    {
        var service = new Service
        {
            ClinicId = _clinic.Id,
            Name = "Genel Muayene",
            DurationMinutes = 30,
            Price = 500m,
            IsActive = true
        };

        _context.Services.Add(service);
        _context.SaveChanges();

        _context.VeterinarianServices.Add(
            new VeterinarianService
            {
                VeterinarianId = _veterinarian.Id,
                ServiceId = service.Id
            });

        var owner = new ApplicationUser
        {
            UserName = "owner@test.local",
            Email = "owner@test.local",
            FullName = "Test Kullanici",
            IsActive = true
        };

        var pet = new Pet
        {
            Owner = owner,
            Name = "Boncuk",
            Species = "Kedi"
        };

        var timeZone =
            AppointmentService.ResolveClinicTimeZone(
                _clinic.TimeZoneId);

        var localNow = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.UtcNow, timeZone);

        var date = localNow.Date.AddDays(7);

        while (date.DayOfWeek != DayOfWeek.Monday)
        {
            date = date.AddDays(1);
        }

        var localStart = DateTime.SpecifyKind(
            date.AddHours(11),
            DateTimeKind.Unspecified);

        var startUtc = TimeZoneInfo.ConvertTimeToUtc(
            localStart, timeZone);

        var appointment = new Appointment
        {
            Pet = pet,
            VeterinarianId = _veterinarian.Id,
            ServiceId = service.Id,
            StartTimeUtc = startUtc,
            EndTimeUtc = startUtc.AddMinutes(30),
            ServiceDurationMinutesSnapshot = 30,
            ServicePriceSnapshot = 500m,
            Status = status
        };

        _context.AddRange(owner, pet, appointment);
        _context.SaveChanges();

        return appointment;
    }

    // Test 1: Admin müsaitlik ekleyebilir,
    // düzenleyebilir ve silebilir.
    [Fact]
    public async Task Availability_AdminCanCreateUpdateAndDelete()
    {
        var availability = await CreateAvailabilityAsync();

        Assert.Equal(
            DayOfWeek.Monday, availability.DayOfWeek);

        Assert.Equal(
            new TimeOnly(9, 0), availability.StartTime);

        var model = CreateModel(
            DayOfWeek.Tuesday, 10, 16);

        var result = await _service.UpdateAvailabilityAsync(
            _admin,
            _veterinarian.Id,
            availability.Id,
            model);

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        var updated = await _context
            .VeterinarianAvailabilities
            .SingleAsync(a => a.Id == availability.Id);

        Assert.Equal(DayOfWeek.Tuesday, updated.DayOfWeek);
        Assert.Equal(new TimeOnly(10, 0), updated.StartTime);
        Assert.Equal(new TimeOnly(16, 0), updated.EndTime);

        var page = await _service.GetAvailabilitiesAsync(
            _admin, _veterinarian.Id);

        Assert.NotNull(page);
        Assert.True(page.CanManage);
        Assert.Single(page.Availabilities);

        result = await _service.DeleteAvailabilityAsync(
            _admin, _veterinarian.Id, availability.Id);

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        Assert.Empty(_context.VeterinarianAvailabilities);
    }

    // Test 2: Geçersiz saat aralıkları engellenir.
    [Fact]
    public async Task CreateAvailability_RejectsInvalidTimeRange()
    {
        var models = new[]
        {
            CreateModel(DayOfWeek.Monday, 15, 10),
            CreateModel(DayOfWeek.Monday, 12, 12),
            new VeterinarianAvailabilityViewModel
            {
                DayOfWeek = DayOfWeek.Monday,
                StartTime = null,
                EndTime = new TimeOnly(12, 0),
                IsAvailable = true
            }
        };

        foreach (var model in models)
        {
            var result =
                await _service.CreateAvailabilityAsync(
                    _admin, _veterinarian.Id, model);

            Assert.False(result.Succeeded);

            Assert.Equal(
                ServiceStatusCode.ValidationError,
                result.StatusCode);
        }

        Assert.Empty(_context.VeterinarianAvailabilities);
    }

    // Test 3: Klinik çalışma saatlerine
    // uymayan vardiyalar engellenir.
    [Fact]
    public async Task CreateAvailability_RejectsOutsideClinicHours()
    {
        var models = new[]
        {
            CreateModel(DayOfWeek.Monday, 8, 12),
            CreateModel(DayOfWeek.Monday, 15, 19),
            CreateModel(DayOfWeek.Sunday, 10, 12)
        };

        foreach (var model in models)
        {
            var result =
                await _service.CreateAvailabilityAsync(
                    _admin, _veterinarian.Id, model);

            Assert.False(result.Succeeded);

            Assert.Equal(
                ServiceStatusCode.ValidationError,
                result.StatusCode);
        }

        Assert.Empty(_context.VeterinarianAvailabilities);
    }

    // Test 4: Çakışan vardiyalar engellenir,
    // çakışmayan vardiyalar kabul edilir.
    [Fact]
    public async Task CreateAvailability_RejectsOverlappingShifts()
    {
        var first = CreateModel(
            DayOfWeek.Monday, 9, 12);

        var result = await _service.CreateAvailabilityAsync(
            _admin, _veterinarian.Id, first);

        Assert.True(result.Succeeded);

        var overlap = CreateModel(
            DayOfWeek.Monday, 11, 15);

        result = await _service.CreateAvailabilityAsync(
            _admin, _veterinarian.Id, overlap);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Conflict,
            result.StatusCode);

        var second = CreateModel(
            DayOfWeek.Monday, 12, 16);

        result = await _service.CreateAvailabilityAsync(
            _admin, _veterinarian.Id, second);

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        var saved = await _context
            .VeterinarianAvailabilities
            .Where(a =>
                a.VeterinarianId == _veterinarian.Id)
            .ToListAsync();

        Assert.Equal(2, saved.Count);
    }

    // Test 5: Veteriner yalnızca kendi
    // müsaitliklerini yönetebilir.
    [Fact]
    public async Task Availability_VeterinarianCanOnlyManageOwnShifts()
    {
        var otherVeterinarian = CreateVeterinarian(
            "Ikinci Veteriner", "VET-002");

        var actor = CreateActor(
            AppRoles.Veterinarian,
            _veterinarian.UserId);

        var model = CreateModel(
            DayOfWeek.Monday, 9, 12);

        var result = await _service.CreateAvailabilityAsync(
            actor, _veterinarian.Id, model);

        Assert.True(result.Succeeded);

        var ownAvailability = await _context
            .VeterinarianAvailabilities
            .SingleAsync(a =>
                a.VeterinarianId == _veterinarian.Id);

        result = await _service.CreateAvailabilityAsync(
            _admin, otherVeterinarian.Id, model);

        Assert.True(result.Succeeded);

        var otherAvailability = await _context
            .VeterinarianAvailabilities
            .SingleAsync(a =>
                a.VeterinarianId == otherVeterinarian.Id);

        var updatedModel = CreateModel(
            DayOfWeek.Monday, 10, 13);

        result = await _service.UpdateAvailabilityAsync(
            actor,
            _veterinarian.Id,
            ownAvailability.Id,
            updatedModel);

        Assert.True(result.Succeeded);

        // Başka veteriner adına kayıt oluşturma.
        result = await _service.CreateAvailabilityAsync(
            actor, otherVeterinarian.Id, updatedModel);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Forbidden,
            result.StatusCode);

        // Başka veterinerin kaydını düzenleme.
        result = await _service.UpdateAvailabilityAsync(
            actor,
            otherVeterinarian.Id,
            otherAvailability.Id,
            updatedModel);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Forbidden,
            result.StatusCode);

        // Kendi veteriner ID'siyle başka vardiya ID'si
        // gönderilmesi de engellenmeli.
        result = await _service.UpdateAvailabilityAsync(
            actor,
            _veterinarian.Id,
            otherAvailability.Id,
            updatedModel);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.NotFound,
            result.StatusCode);

        // Başka veterinerin kaydını silme.
        result = await _service.DeleteAvailabilityAsync(
            actor,
            otherVeterinarian.Id,
            otherAvailability.Id);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Forbidden,
            result.StatusCode);

        result = await _service.DeleteAvailabilityAsync(
            actor,
            _veterinarian.Id,
            ownAvailability.Id);

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        var remaining = Assert.Single(
            _context.VeterinarianAvailabilities.ToList());

        Assert.Equal(
            otherVeterinarian.Id,
            remaining.VeterinarianId);

        Assert.Equal(
            new TimeOnly(9, 0),
            remaining.StartTime);

        var otherPage =
            await _service.GetAvailabilitiesAsync(
                actor, otherVeterinarian.Id);

        Assert.Null(otherPage);
    }

    // Test 6: Member aktif müsaitlikleri görebilir
    // ancak yönetim işlemi yapamaz.
    [Fact]
    public async Task Availability_MemberHasReadOnlyAccess()
    {
        var availability = await CreateAvailabilityAsync();

        var inactiveModel = CreateModel(
            DayOfWeek.Tuesday, 9, 12, false);

        var result = await _service.CreateAvailabilityAsync(
            _admin, _veterinarian.Id, inactiveModel);

        Assert.True(result.Succeeded);

        var member = CreateActor(AppRoles.Member);

        var page = await _service.GetAvailabilitiesAsync(
            member, _veterinarian.Id);

        Assert.NotNull(page);
        Assert.False(page.CanManage);

        var visible = Assert.Single(page.Availabilities);

        Assert.True(visible.IsAvailable);
        Assert.Equal(availability.Id, visible.Id);

        var model = CreateModel(
            DayOfWeek.Wednesday, 10, 12);

        var createResult =
            await _service.CreateAvailabilityAsync(
                member, _veterinarian.Id, model);

        var updateResult =
            await _service.UpdateAvailabilityAsync(
                member,
                _veterinarian.Id,
                availability.Id,
                model);

        var deleteResult =
            await _service.DeleteAvailabilityAsync(
                member,
                _veterinarian.Id,
                availability.Id);

        foreach (var denied in new[]
        {
            createResult, updateResult, deleteResult
        })
        {
            Assert.False(denied.Succeeded);

            Assert.Equal(
                ServiceStatusCode.Forbidden,
                denied.StatusCode);
        }

        _context.ChangeTracker.Clear();

        Assert.Equal(2,
            await _context.VeterinarianAvailabilities
                .CountAsync());

        var saved = await _context
            .VeterinarianAvailabilities
            .SingleAsync(a => a.Id == availability.Id);

        Assert.Equal(new TimeOnly(9, 0), saved.StartTime);
        Assert.Equal(new TimeOnly(17, 0), saved.EndTime);
    }

    // Test 7: Aktif randevuyu vardiya dışında
    // bırakan düzenlemeler engellenir.
    [Fact]
    public async Task UpdateAvailability_ProtectsActiveAppointments()
    {
        var availability = await CreateAvailabilityAsync();

        var appointment = CreateAppointment(
            AppointmentStatus.Pending);

        // Randevu 11.00-11.30 arasında.
        // Yeni vardiya randevuyu kapsamıyor.
        var invalidModel = CreateModel(
            DayOfWeek.Monday, 13, 17);

        var result = await _service.UpdateAvailabilityAsync(
            _admin,
            _veterinarian.Id,
            availability.Id,
            invalidModel);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Conflict,
            result.StatusCode);

        // Onaylanmış randevu da korunmalı.
        appointment.Status = AppointmentStatus.Approved;
        _context.SaveChanges();

        result = await _service.UpdateAvailabilityAsync(
            _admin,
            _veterinarian.Id,
            availability.Id,
            invalidModel);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Conflict,
            result.StatusCode);

        // Vardiyanın pasifleştirilmesi de engellenmeli.
        var inactiveModel = CreateModel(
            DayOfWeek.Monday, 9, 17, false);

        result = await _service.UpdateAvailabilityAsync(
            _admin,
            _veterinarian.Id,
            availability.Id,
            inactiveModel);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Conflict,
            result.StatusCode);

        _context.ChangeTracker.Clear();

        var saved = await _context
            .VeterinarianAvailabilities
            .AsNoTracking()
            .SingleAsync(a => a.Id == availability.Id);

        Assert.True(saved.IsAvailable);
        Assert.Equal(new TimeOnly(9, 0), saved.StartTime);
        Assert.Equal(new TimeOnly(17, 0), saved.EndTime);

        // Randevuyu kapsayan değişiklik kabul edilmeli.
        var validModel = CreateModel(
            DayOfWeek.Monday, 10, 16);

        result = await _service.UpdateAvailabilityAsync(
            _admin,
            _veterinarian.Id,
            availability.Id,
            validModel);

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        var updated = await _context
            .VeterinarianAvailabilities
            .SingleAsync(a => a.Id == availability.Id);

        Assert.Equal(new TimeOnly(10, 0), updated.StartTime);
        Assert.Equal(new TimeOnly(16, 0), updated.EndTime);

        Assert.True(await _context.Appointments.AnyAsync(
            a => a.Id == appointment.Id));
    }

    // Test 8: Aktif randevusu olan vardiya silinemez.
    [Fact]
    public async Task DeleteAvailability_ProtectsActiveAppointments()
    {
        var availability = await CreateAvailabilityAsync();

        var appointment = CreateAppointment(
            AppointmentStatus.Pending);

        var result = await _service.DeleteAvailabilityAsync(
            _admin, _veterinarian.Id, availability.Id);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Conflict,
            result.StatusCode);

        appointment.Status = AppointmentStatus.Approved;
        _context.SaveChanges();

        result = await _service.DeleteAvailabilityAsync(
            _admin, _veterinarian.Id, availability.Id);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Conflict,
            result.StatusCode);

        Assert.True(await _context
            .VeterinarianAvailabilities
            .AnyAsync(a => a.Id == availability.Id));

        // Randevu iptal edildikten sonra
        // vardiya silinebilmeli.
        appointment.Status = AppointmentStatus.Cancelled;
        appointment.CancellationReason = "Test iptali";

        _context.SaveChanges();

        result = await _service.DeleteAvailabilityAsync(
            _admin, _veterinarian.Id, availability.Id);

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        Assert.Empty(_context.VeterinarianAvailabilities);

        // Vardiya silinse bile randevu kaydı korunmalı.
        var savedAppointment = await _context.Appointments
            .SingleAsync(a => a.Id == appointment.Id);

        Assert.Equal(
            AppointmentStatus.Cancelled,
            savedAppointment.Status);
    }

    // Geçici test veritabanını kapatma.
    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }
}
