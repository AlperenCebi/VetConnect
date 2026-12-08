
using System.ComponentModel.DataAnnotations;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Services;
using VetConnect.Web.ViewModels.Clinic;

namespace VetConnect.Tests;

public class ClinicServiceTests
{
    private ApplicationDbContext CreateContext(
        SqliteConnection connection)
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite(connection)
                .Options;

        var context = new ApplicationDbContext(options);

        context.Database.Migrate();

        ClinicSeedService seedService =
            new ClinicSeedService(context);

        seedService.Seed();

        return context;
    }

    private Veterinarian CreateVeterinarian(
        ApplicationDbContext context)
    {
        var clinic = context.Clinics.Single();

        ApplicationUser user = new ApplicationUser
        {
            UserName = "vet@test.local",
            Email = "vet@test.local",
            FullName = "Test Veteriner",
            IsActive = true
        };

        Veterinarian veterinarian = new Veterinarian
        {
            User = user,
            ClinicId = clinic.Id,
            LicenseNumber = "TEST-VET-001",
            IsActive = true
        };

        context.Veterinarians.Add(veterinarian);
        context.SaveChanges();

        return veterinarian;
    }

    [Fact]
    public void UpdateClinic_RejectsEmptyName()
    {
        using var connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        connection.Open();

        using var context = CreateContext(connection);

        ClinicService clinicService =
            new ClinicService(context);

        var originalName = context.Clinics.Single().Name;

        ClinicEditViewModel model = new ClinicEditViewModel
        {
            Name = "",
            Address = "Sakarya",
            Phone = "0264 000 00 00"
        };

        Assert.Throws<ValidationException>(() =>
        {
            clinicService.UpdateClinic(model);
        });

        context.ChangeTracker.Clear();

        Assert.Equal(
            originalName,
            context.Clinics.Single().Name);
    }

    [Fact]
    public void UpdateWorkingHours_RejectsInvalidTimeRange()
    {
        using var connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        connection.Open();

        using var context = CreateContext(connection);

        ClinicService clinicService =
            new ClinicService(context);

        var model = clinicService.GetWorkingHours()!;

        var monday = model.WorkingHours.Single(
            h => h.DayOfWeek == DayOfWeek.Monday);

        monday.OpenTime = new TimeOnly(18, 0);
        monday.CloseTime = new TimeOnly(9, 0);

        Assert.Throws<ValidationException>(() =>
        {
            clinicService.UpdateWorkingHours(model);
        });

        context.ChangeTracker.Clear();

        var savedHours = context.ClinicWorkingHours.Single(
            h => h.DayOfWeek == DayOfWeek.Monday);

        Assert.Equal<TimeOnly?>(
            new TimeOnly(9, 0), savedHours.OpenTime);

        Assert.Equal<TimeOnly?>(
            new TimeOnly(18, 0), savedHours.CloseTime);
    }

    [Fact]
    public void UpdateWorkingHours_RejectsVeterinarianConflict()
    {
        using var connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        connection.Open();

        using var context = CreateContext(connection);

        var veterinarian = CreateVeterinarian(context);

        VeterinarianAvailability availability =
            new VeterinarianAvailability
            {
                VeterinarianId = veterinarian.Id,
                DayOfWeek = DayOfWeek.Monday,
                StartTime = new TimeOnly(9, 0),
                EndTime = new TimeOnly(17, 0),
                IsAvailable = true
            };

        context.VeterinarianAvailabilities.Add(availability);
        context.SaveChanges();

        ClinicService clinicService =
            new ClinicService(context);

        var model = clinicService.GetWorkingHours()!;

        var monday = model.WorkingHours.Single(
            h => h.DayOfWeek == DayOfWeek.Monday);

        monday.CloseTime = new TimeOnly(16, 0);

        var exception = Assert.Throws<ValidationException>(() =>
        {
            clinicService.UpdateWorkingHours(model);
        });

        Assert.Contains("müsaitlikleriyle", exception.Message);

        context.ChangeTracker.Clear();

        var savedHours = context.ClinicWorkingHours.Single(
            h => h.DayOfWeek == DayOfWeek.Monday);

        Assert.Equal<TimeOnly?>(
            new TimeOnly(18, 0), savedHours.CloseTime);
    }

    [Theory]
    [InlineData(AppointmentStatus.Pending)]
    [InlineData(AppointmentStatus.Approved)]
    public void UpdateWorkingHours_RejectsAppointmentConflict(
        AppointmentStatus status)
    {
        using var connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        connection.Open();

        using var context = CreateContext(connection);

        var clinic = context.Clinics.Single();
        var veterinarian = CreateVeterinarian(context);

        Service service = new Service
        {
            ClinicId = clinic.Id,
            Name = "Genel Muayene",
            DurationMinutes = 30,
            Price = 500m,
            IsActive = true
        };

        ApplicationUser owner = new ApplicationUser
        {
            UserName = "owner@test.local",
            Email = "owner@test.local",
            FullName = "Test Kullanıcı"
        };

        Pet pet = new Pet
        {
            Owner = owner,
            Name = "Boncuk",
            Species = "Kedi"
        };

        // Gelecekteki bir pazartesi gününü belirliyoruz.
        DateTime day = DateTime.UtcNow.Date.AddDays(7);

        while (day.DayOfWeek != DayOfWeek.Monday)
        {
            day = day.AddDays(1);
        }

        var localStart = DateTime.SpecifyKind(
            day.AddHours(16),
            DateTimeKind.Unspecified);

        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(
            clinic.TimeZoneId);

        var startUtc = TimeZoneInfo.ConvertTimeToUtc(
            localStart, timeZone);

        Appointment appointment = new Appointment
        {
            Pet = pet,
            VeterinarianId = veterinarian.Id,
            Service = service,
            StartTimeUtc = startUtc,
            EndTimeUtc = startUtc.AddMinutes(30),
            ServiceDurationMinutesSnapshot = 30,
            ServicePriceSnapshot = 500m,
            Status = status
        };

        context.AddRange(owner, pet, service, appointment);
        context.SaveChanges();

        ClinicService clinicService =
            new ClinicService(context);

        var model = clinicService.GetWorkingHours()!;

        var monday = model.WorkingHours.Single(
            h => h.DayOfWeek == DayOfWeek.Monday);

        monday.CloseTime = new TimeOnly(16, 15);

        var exception = Assert.Throws<ValidationException>(() =>
        {
            clinicService.UpdateWorkingHours(model);
        });

        Assert.Contains("randevuyla", exception.Message);

        context.ChangeTracker.Clear();

        var savedHours = context.ClinicWorkingHours.Single(
            h => h.DayOfWeek == DayOfWeek.Monday);

        Assert.Equal<TimeOnly?>(
            new TimeOnly(18, 0), savedHours.CloseTime);
    }
}
