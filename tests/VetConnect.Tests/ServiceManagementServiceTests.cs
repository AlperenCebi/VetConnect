using System.ComponentModel.DataAnnotations;
using VetConnect.Web.ViewModels.Service;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Services;

namespace VetConnect.Tests;

public class ServiceManagementServiceTests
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

        return context;
    }

    private Service CreateTestService(
        ApplicationDbContext context)
    {
        Clinic clinic = new Clinic
        {
            Name = "Test Veteriner Kliniği",
            Address = "Sakarya",
            Phone = "0264 000 00 00",
            IsActive = true
        };

        Service service = new Service
        {
            Clinic = clinic,
            Name = "Genel Muayene",
            DurationMinutes = 30,
            Price = 500m,
            IsActive = true
        };

        context.AddRange(clinic, service);
        context.SaveChanges();

        return service;
    }

    private Veterinarian CreateTestVeterinarian(
        ApplicationDbContext context, Service service)
    {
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
            ClinicId = service.ClinicId,
            LicenseNumber = "TEST-VET-001",
            Title = "Veteriner Hekim",
            IsActive = true
        };

        context.Veterinarians.Add(veterinarian);
        context.SaveChanges();

        return veterinarian;
    }

    [Fact]
    public void DeleteService_RemovesUnrelatedService()
    {
        using var connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        connection.Open();

        using var context = CreateContext(connection);

        var service = CreateTestService(context);

        ServiceManagementService managementService =
            new ServiceManagementService(context);

        managementService.DeleteService(service.Id);

        context.ChangeTracker.Clear();

        Assert.False(context.Services.Any(
            s => s.Id == service.Id));
    }

    [Fact]
    public void DeleteService_DeactivatesVeterinarianService()
    {
        using var connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        connection.Open();

        using var context = CreateContext(connection);

        var service = CreateTestService(context);

        var veterinarian =
            CreateTestVeterinarian(context, service);

        VeterinarianService relation =
            new VeterinarianService
            {
                VeterinarianId = veterinarian.Id,
                ServiceId = service.Id
            };

        context.VeterinarianServices.Add(relation);
        context.SaveChanges();

        ServiceManagementService managementService =
            new ServiceManagementService(context);

        managementService.DeleteService(service.Id);

        context.ChangeTracker.Clear();

        var savedService = context.Services.Single(
            s => s.Id == service.Id);

        Assert.False(savedService.IsActive);

        Assert.True(context.VeterinarianServices.Any(
            vs => vs.ServiceId == service.Id));

        Assert.Empty(managementService.GetServices());

        Assert.Single(managementService.GetServices(true));

        Assert.Null(managementService.GetServiceById(
            service.Id));

        Assert.NotNull(managementService.GetServiceById(
            service.Id, true));
    }

    [Fact]
    public void DeleteService_PreservesAppointment()
    {
        using var connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        connection.Open();

        using var context = CreateContext(connection);

        var service = CreateTestService(context);

        var veterinarian =
            CreateTestVeterinarian(context, service);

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

        var startTime = new DateTime(
            2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);

        Appointment appointment = new Appointment
        {
            Pet = pet,
            VeterinarianId = veterinarian.Id,
            ServiceId = service.Id,
            StartTimeUtc = startTime,
            EndTimeUtc = startTime.AddMinutes(30),
            ServiceDurationMinutesSnapshot = 30,
            ServicePriceSnapshot = 500m
        };

        context.AddRange(owner, pet, appointment);
        context.SaveChanges();

        ServiceManagementService managementService =
            new ServiceManagementService(context);

        managementService.DeleteService(service.Id);

        context.ChangeTracker.Clear();

        var savedService = context.Services.Single(
            s => s.Id == service.Id);

        Assert.False(savedService.IsActive);

        var savedAppointment = context.Appointments.Single(
            a => a.Id == appointment.Id);

        Assert.Equal(service.Id, savedAppointment.ServiceId);

        Assert.Equal(
            30, savedAppointment.ServiceDurationMinutesSnapshot);

        Assert.Equal(
            500m, savedAppointment.ServicePriceSnapshot);
    }

    [Fact]
    public void ActivateService_MakesServiceVisibleAgain()
    {
        using var connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        connection.Open();

        using var context = CreateContext(connection);

        var service = CreateTestService(context);

        service.IsActive = false;
        context.SaveChanges();

        ServiceManagementService managementService =
            new ServiceManagementService(context);

        Assert.Empty(managementService.GetServices());

        managementService.ActivateService(service.Id);

        context.ChangeTracker.Clear();

        var savedService = context.Services.Single(
            s => s.Id == service.Id);

        Assert.True(savedService.IsActive);

        Assert.Single(managementService.GetServices());

        Assert.NotNull(managementService.GetServiceById(
            service.Id));
    }

    [Theory]
    [InlineData(3, 500)]
    [InlineData(30, -100)]
    public void CreateService_RejectsInvalidValues(
        int duration, int price)
    {
        using var connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        connection.Open();

        using var context = CreateContext(connection);

        CreateTestService(context);

        ServiceManagementService managementService =
            new ServiceManagementService(context);

        ServiceFormViewModel model = new ServiceFormViewModel
        {
            Name = "Yeni Test Hizmeti",
            Description = "Doğrulama testi",
            DurationMinutes = duration,
            Price = price
        };

        Assert.Throws<ValidationException>(() =>
        {
            managementService.CreateService(model);
        });

        context.ChangeTracker.Clear();

        Assert.Single(context.Services);
    }

}
