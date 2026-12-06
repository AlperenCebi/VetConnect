
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Services;

namespace VetConnect.Tests;

public class ClinicSeedServiceTests
{
    private ApplicationDbContext CreateContext(
        SqliteConnection connection)
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite(connection)
                .Options;

        return new ApplicationDbContext(options);
    }

    [Fact]
    public void Seed_CreatesClinicAndSevenDays_WithoutDuplicates()
    {
        using var connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        connection.Open();

        using var context = CreateContext(connection);

        context.Database.Migrate();

        ClinicSeedService seedService =
            new ClinicSeedService(context);

        // İlk çalıştırma
        seedService.Seed();

        Assert.Equal(1, context.Clinics.Count());
        Assert.Equal(7, context.ClinicWorkingHours.Count());

        // Uygulamanın tekrar başlatılmasını simüle ediyoruz.
        using var secondContext = CreateContext(connection);

        ClinicSeedService secondSeedService =
            new ClinicSeedService(secondContext);

        secondSeedService.Seed();

        Assert.Equal(1, secondContext.Clinics.Count());
        Assert.Equal(7, secondContext.ClinicWorkingHours.Count());

        var workingHours = secondContext.ClinicWorkingHours
            .AsNoTracking()
            .ToList();

        // Haftanın yedi farklı gününün bulunduğunu kontrol ediyoruz.
        Assert.Equal(7, workingHours
            .Select(h => h.DayOfWeek)
            .Distinct()
            .Count());

        foreach (var hour in workingHours)
        {
            if (hour.DayOfWeek == DayOfWeek.Sunday)
            {
                Assert.True(hour.IsClosed);
                Assert.Null(hour.OpenTime);
                Assert.Null(hour.CloseTime);
            }
            else if (hour.DayOfWeek == DayOfWeek.Saturday)
            {
                Assert.False(hour.IsClosed);
                Assert.Equal<TimeOnly?>(
                    new TimeOnly(9, 0), hour.OpenTime);
                Assert.Equal<TimeOnly?>(
                    new TimeOnly(14, 0), hour.CloseTime);
            }
            else
            {
                Assert.False(hour.IsClosed);
                Assert.Equal<TimeOnly?>(
                    new TimeOnly(9, 0), hour.OpenTime);
                Assert.Equal<TimeOnly?>(
                    new TimeOnly(18, 0), hour.CloseTime);
            }
        }
    }

    [Fact]
    public void Seed_PreservesExistingClinicAndWorkingHours()
    {
        using var connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        connection.Open();

        using var context = CreateContext(connection);

        context.Database.Migrate();

        ClinicSeedService seedService =
            new ClinicSeedService(context);

        seedService.Seed();

        // Yönetici tarafından yapılan değişiklikleri simüle ediyoruz.
        var clinic = context.Clinics.Single();

        clinic.Name = "Güncellenmiş Veteriner Kliniği";
        clinic.Address = "Serdivan, Sakarya";
        clinic.Phone = "0264 111 22 33";

        var monday = context.ClinicWorkingHours
            .Single(h => h.DayOfWeek == DayOfWeek.Monday);

        monday.OpenTime = new TimeOnly(10, 0);
        monday.CloseTime = new TimeOnly(19, 0);

        context.SaveChanges();

        // Yeni bir DbContext ile tekrar çalıştırıyoruz.
        using var secondContext = CreateContext(connection);

        ClinicSeedService secondSeedService =
            new ClinicSeedService(secondContext);

        secondSeedService.Seed();

        var updatedClinic = secondContext.Clinics.Single();

        var updatedMonday = secondContext.ClinicWorkingHours
            .Single(h => h.DayOfWeek == DayOfWeek.Monday);

        Assert.Equal(clinic.Id, updatedClinic.Id);
        Assert.Equal("Güncellenmiş Veteriner Kliniği",
            updatedClinic.Name);
        Assert.Equal("Serdivan, Sakarya",
            updatedClinic.Address);
        Assert.Equal("0264 111 22 33",
            updatedClinic.Phone);

        Assert.Equal<TimeOnly?>(
            new TimeOnly(10, 0), updatedMonday.OpenTime);

        Assert.Equal<TimeOnly?>(
            new TimeOnly(19, 0), updatedMonday.CloseTime);

        Assert.Equal(1, secondContext.Clinics.Count());
        Assert.Equal(7, secondContext.ClinicWorkingHours.Count());
    }

    [Fact]
    public void Seed_DoesNotThrow_WhenTablesDoNotExist()
    {
        using var connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        connection.Open();

        using var context = CreateContext(connection);

        // Bilerek migration uygulamıyoruz.

        ClinicSeedService seedService =
            new ClinicSeedService(context);

        var exception = Record.Exception(() =>
            seedService.Seed());

        Assert.Null(exception);
    }
}
