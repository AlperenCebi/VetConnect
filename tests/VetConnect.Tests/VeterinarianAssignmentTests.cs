
using System.Security.Claims;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Security;
using VetConnect.Web.Services;

namespace VetConnect.Tests;

public class VeterinarianAssignmentTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ApplicationDbContext _context;
    private readonly VeterinarianManagementService _service;
    private readonly Veterinarian _veterinarian;
    private readonly ClaimsPrincipal _admin;

    // Her test için bağımsız veritabanı ve başlangıç verileri.
    public VeterinarianAssignmentTests()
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

        var clinic = _context.Clinics.Single();

        var user = new ApplicationUser
        {
            UserName = "vet@test.local",
            Email = "vet@test.local",
            FullName = "Test Veteriner",
            IsActive = true
        };

        _veterinarian = new Veterinarian
        {
            User = user,
            ClinicId = clinic.Id,
            LicenseNumber = "VET-TEST-001",
            IsActive = true
        };

        _context.Veterinarians.Add(_veterinarian);
        _context.SaveChanges();

        _service = new VeterinarianManagementService(
            _context,
            new ResourceOwnershipService(_context));

        _admin = CreateActor(AppRoles.Admin);
    }

    // Test kullanıcısı oluşturma.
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

    // Test uzmanlığı oluşturma.
    private Specialty CreateSpecialty(string name)
    {
        var specialty = new Specialty
        {
            Name = name
        };

        _context.Specialties.Add(specialty);
        _context.SaveChanges();

        return specialty;
    }

    // Test hizmeti oluşturma.
    private Service CreateService(
        string name, bool isActive = true)
    {
        var service = new Service
        {
            ClinicId = _veterinarian.ClinicId,
            Name = name,
            DurationMinutes = 30,
            Price = 500m,
            IsActive = isActive
        };

        _context.Services.Add(service);
        _context.SaveChanges();

        return service;
    }

    // Test 1: Uzmanlık atama ve kaldırma.
    [Fact]
    public void UpdateSpecialtyAssignments_AddsAndRemovesRelations()
    {
        var first = CreateSpecialty("Cerrahi");
        var second = CreateSpecialty("Dahiliye");

        var result = _service.UpdateSpecialtyAssignments(
            _admin,
            _veterinarian.Id,
            new List<int>
            {
                first.Id,
                second.Id,
                first.Id
            });

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        var assigned = _context.VeterinarianSpecialties
            .Where(vs =>
                vs.VeterinarianId == _veterinarian.Id)
            .ToList();

        // Tekrarlanan ID yeni bir ilişki oluşturmamalı.
        Assert.Equal(2, assigned.Count);

        result = _service.UpdateSpecialtyAssignments(
            _admin,
            _veterinarian.Id,
            new List<int> { second.Id });

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        var remaining = Assert.Single(
            _context.VeterinarianSpecialties
                .Where(vs =>
                    vs.VeterinarianId == _veterinarian.Id)
                .ToList());

        Assert.Equal(second.Id, remaining.SpecialtyId);

        // Uzmanlığın kendisi silinmemeli.
        Assert.True(_context.Specialties.Any(
            s => s.Id == first.Id));

        var page = _service.GetSpecialtyAssignments(
            _admin, _veterinarian.Id);

        Assert.NotNull(page);
        Assert.Contains(second.Id, page.SelectedIds);
        Assert.DoesNotContain(first.Id, page.SelectedIds);
    }

    // Test 2: Geçersiz uzmanlık ID'si engellenir.
    [Fact]
    public void UpdateSpecialtyAssignments_RejectsInvalidId()
    {
        var specialty = CreateSpecialty("Cerrahi");

        var initialResult = _service.UpdateSpecialtyAssignments(
            _admin,
            _veterinarian.Id,
            new List<int> { specialty.Id });

        Assert.True(initialResult.Succeeded);

        var result = _service.UpdateSpecialtyAssignments(
            _admin,
            _veterinarian.Id,
            new List<int> { int.MaxValue });

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.ValidationError,
            result.StatusCode);

        _context.ChangeTracker.Clear();

        // Başarısız işlem mevcut atamayı bozmamalı.
        var saved = Assert.Single(
            _context.VeterinarianSpecialties
                .Where(vs =>
                    vs.VeterinarianId == _veterinarian.Id)
                .ToList());

        Assert.Equal(specialty.Id, saved.SpecialtyId);
    }

    // Test 3: Hizmet atama ve kaldırma.
    [Fact]
    public void UpdateServiceAssignments_AddsAndRemovesRelations()
    {
        var first = CreateService("Genel Muayene");
        var second = CreateService("Asilama");

        var result = _service.UpdateServiceAssignments(
            _admin,
            _veterinarian.Id,
            new List<int> { first.Id, second.Id });

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        Assert.Equal(2,
            _context.VeterinarianServices.Count(vs =>
                vs.VeterinarianId == _veterinarian.Id));

        result = _service.UpdateServiceAssignments(
            _admin,
            _veterinarian.Id,
            new List<int> { second.Id });

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        var remaining = Assert.Single(
            _context.VeterinarianServices
                .Where(vs =>
                    vs.VeterinarianId == _veterinarian.Id)
                .ToList());

        Assert.Equal(second.Id, remaining.ServiceId);

        // Hizmet kaydının kendisi korunmalı.
        Assert.True(_context.Services.Any(
            s => s.Id == first.Id));

        var page = _service.GetServiceAssignments(
            _admin, _veterinarian.Id);

        Assert.NotNull(page);
        Assert.Contains(second.Id, page.SelectedIds);
        Assert.DoesNotContain(first.Id, page.SelectedIds);
    }

    // Test 4: Pasif hizmet yeni olarak atanamaz,
    // ancak mevcut ataması korunabilir.
    [Fact]
    public void UpdateServiceAssignments_RejectsInactiveService()
    {
        var inactiveService = CreateService(
            "Pasif Hizmet", false);

        var activeService = CreateService(
            "Aktif Hizmet");

        var result = _service.UpdateServiceAssignments(
            _admin,
            _veterinarian.Id,
            new List<int> { inactiveService.Id });

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.ValidationError,
            result.StatusCode);

        Assert.Empty(_context.VeterinarianServices
            .Where(vs =>
                vs.VeterinarianId == _veterinarian.Id));

        result = _service.UpdateServiceAssignments(
            _admin,
            _veterinarian.Id,
            new List<int> { activeService.Id });

        Assert.True(result.Succeeded);

        // Atanmış hizmeti sonradan pasifleştir.
        activeService.IsActive = false;
        _context.SaveChanges();

        result = _service.UpdateServiceAssignments(
            _admin,
            _veterinarian.Id,
            new List<int> { activeService.Id });

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        var saved = Assert.Single(
            _context.VeterinarianServices
                .Where(vs =>
                    vs.VeterinarianId == _veterinarian.Id)
                .ToList());

        Assert.Equal(activeService.Id, saved.ServiceId);
    }

    // Test 5: Admin olmayan kullanıcılar atama yapamaz.
    [Fact]
    public void UpdateAssignments_RejectsNonAdminUsers()
    {
        var specialty = CreateSpecialty("Cerrahi");
        var service = CreateService("Genel Muayene");

        var actors = new[]
        {
            CreateActor(AppRoles.Member),
            CreateActor(
                AppRoles.Veterinarian,
                _veterinarian.UserId)
        };

        foreach (var actor in actors)
        {
            var specialtyResult =
                _service.UpdateSpecialtyAssignments(
                    actor,
                    _veterinarian.Id,
                    new List<int> { specialty.Id });

            var serviceResult =
                _service.UpdateServiceAssignments(
                    actor,
                    _veterinarian.Id,
                    new List<int> { service.Id });

            Assert.False(specialtyResult.Succeeded);
            Assert.False(serviceResult.Succeeded);

            Assert.Equal(
                ServiceStatusCode.Forbidden,
                specialtyResult.StatusCode);

            Assert.Equal(
                ServiceStatusCode.Forbidden,
                serviceResult.StatusCode);

            Assert.Null(_service.GetSpecialtyAssignments(
                actor, _veterinarian.Id));

            Assert.Null(_service.GetServiceAssignments(
                actor, _veterinarian.Id));
        }

        _context.ChangeTracker.Clear();

        Assert.Empty(_context.VeterinarianSpecialties);
        Assert.Empty(_context.VeterinarianServices);
    }

    // Test 6: Aktif randevuya bağlı hizmet kaldırılamaz.
    [Fact]
    public void UpdateServiceAssignments_ProtectsActiveAppointments()
    {
        var service = CreateService("Genel Muayene");

        var assignmentResult =
            _service.UpdateServiceAssignments(
                _admin,
                _veterinarian.Id,
                new List<int> { service.Id });

        Assert.True(assignmentResult.Succeeded);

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

        var startTime = DateTime.UtcNow.AddDays(7);

        var appointment = new Appointment
        {
            Pet = pet,
            VeterinarianId = _veterinarian.Id,
            ServiceId = service.Id,
            StartTimeUtc = startTime,
            EndTimeUtc = startTime.AddMinutes(30),
            ServiceDurationMinutesSnapshot = 30,
            ServicePriceSnapshot = 500m,
            Status = AppointmentStatus.Pending
        };

        _context.AddRange(owner, pet, appointment);
        _context.SaveChanges();

        // Bekleyen randevu varken kaldırmayı dene.
        var result = _service.UpdateServiceAssignments(
            _admin,
            _veterinarian.Id,
            new List<int>());

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Conflict,
            result.StatusCode);

        // Onaylanmış randevu varken kaldırmayı dene.
        appointment.Status = AppointmentStatus.Approved;
        _context.SaveChanges();

        result = _service.UpdateServiceAssignments(
            _admin,
            _veterinarian.Id,
            new List<int>());

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Conflict,
            result.StatusCode);

        Assert.True(_context.VeterinarianServices.Any(
            vs => vs.VeterinarianId == _veterinarian.Id &&
                  vs.ServiceId == service.Id));

        // Randevu iptal edildiğinde atama kaldırılabilmeli.
        appointment.Status = AppointmentStatus.Cancelled;
        appointment.CancellationReason = "Test iptali";

        _context.SaveChanges();

        result = _service.UpdateServiceAssignments(
            _admin,
            _veterinarian.Id,
            new List<int>());

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        Assert.Empty(_context.VeterinarianServices
            .Where(vs =>
                vs.VeterinarianId == _veterinarian.Id));

        // Randevu kaydının kendisi silinmemeli.
        Assert.True(_context.Appointments.Any(
            a => a.Id == appointment.Id));
    }

    // Test tamamlandığında geçici veritabanını kapat.
    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }
}
