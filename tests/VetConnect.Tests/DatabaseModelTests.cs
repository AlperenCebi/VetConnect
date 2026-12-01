using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Models.Enums;

namespace VetConnect.Tests;

// EF Core veri modelinin, ilk migration'ın, ilişkilerin, silme kısıtlarının ve
// eş zamanlılık korumasının gerçek SQLite veritabanı üzerinde doğrulandığı testlerdir.
public sealed class DatabaseModelTests
{
    private static async Task<(ApplicationDbContext Context, SqliteConnection Connection)> CreateMigratedInMemorySqliteAsync()
    {
        // SQLite in-memory veritabanı, bağlantı açık kaldığı sürece gerçek SQLite motoruyla
        // yabancı anahtar ve CHECK kısıtlarını birebir uygular; diskte kalıcı dosya bırakmaz.
        var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;

        var context = new ApplicationDbContext(options);
        await context.Database.MigrateAsync();
        return (context, connection);
    }

    [Fact]
    public async Task InitialMigration_AppliesCleanly_ToFreshSqliteFileDatabase()
    {
        var tempDbPath = Path.Combine(Path.GetTempPath(), $"vetconnect_test_{Guid.NewGuid():N}.db");
        try
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite($"Data Source={tempDbPath};Foreign Keys=True")
                .Options;

            await using (var context = new ApplicationDbContext(options))
            {
                await context.Database.MigrateAsync();

                var pending = await context.Database.GetPendingMigrationsAsync();
                Assert.Empty(pending);

                var applied = await context.Database.GetAppliedMigrationsAsync();
                Assert.NotEmpty(applied);

                // Identity ve tüm VetConnect alan tablolarının oluşturulduğunu doğruluyoruz.
                var tableNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var conn = context.Database.GetDbConnection();
                await conn.OpenAsync();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table';";
                await using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    tableNames.Add(reader.GetString(0));
                }

                string[] expectedTables =
                [
                    "AspNetUsers",
                    "AspNetRoles",
                    "AspNetUserRoles",
                    "Clinics",
                    "ClinicWorkingHours",
                    "Services",
                    "Veterinarians",
                    "Specialties",
                    "VeterinarianSpecialties",
                    "VeterinarianServices",
                    "VeterinarianAvailabilities",
                    "Pets",
                    "VaccinationRecords",
                    "Appointments"
                ];

                foreach (var expected in expectedTables)
                {
                    Assert.Contains(expected, tableNames);
                }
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
    public async Task FullDomainGraph_PersistsRelationshipsAndSnapshotsCorrectly()
    {
        var (context, connection) = await CreateMigratedInMemorySqliteAsync();
        await using (context)
        await using (connection)
        {
            var owner = new ApplicationUser
            {
                UserName = "owner@vetconnect.local",
                Email = "owner@vetconnect.local",
                FullName = "Ayse Yilmaz"
            };
            var vetUser = new ApplicationUser
            {
                UserName = "vet@vetconnect.local",
                Email = "vet@vetconnect.local",
                FullName = "Dr. Mehmet Kaya"
            };

            var clinic = new Clinic
            {
                Name = "Sakarya Merkez Veteriner Klinigi",
                Address = "Serdivan, Sakarya",
                Phone = "0264 000 00 00",
                TimeZoneId = "Europe/Istanbul"
            };

            var workingHour = new ClinicWorkingHour
            {
                Clinic = clinic,
                DayOfWeek = DayOfWeek.Monday,
                OpenTime = new TimeOnly(9, 0),
                CloseTime = new TimeOnly(18, 0),
                IsClosed = false
            };

            var service = new Service
            {
                Clinic = clinic,
                Name = "Genel Muayene",
                DurationMinutes = 30,
                Price = 650.50m
            };

            var specialty = new Specialty
            {
                Name = "Dahiliye",
                Description = "Ic hastaliklari"
            };

            var vet = new Veterinarian
            {
                User = vetUser,
                Clinic = clinic,
                LicenseNumber = "TR-VET-2026-001",
                Title = "Uzm. Vet. Hek."
            };

            var vetSpecialty = new VeterinarianSpecialty { Veterinarian = vet, Specialty = specialty };
            var vetService = new VeterinarianService { Veterinarian = vet, Service = service };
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
                Owner = owner,
                Name = "Boncuk",
                Species = "Kedi",
                Breed = "Tekir",
                WeightKg = 4.25m,
                MicrochipNumber = "900118001234567"
            };

            var vaccination = new VaccinationRecord
            {
                Pet = pet,
                Veterinarian = vet,
                VaccineName = "Kuduz Asisi",
                AdministeredDate = new DateOnly(2026, 11, 15),
                NextDueDate = new DateOnly(2027, 11, 15)
            };

            var startUtc = new DateTime(2026, 12, 7, 7, 0, 0, DateTimeKind.Utc);
            var appointment = new Appointment
            {
                Pet = pet,
                Veterinarian = vet,
                Service = service,
                StartTimeUtc = startUtc,
                EndTimeUtc = startUtc.AddMinutes(service.DurationMinutes),
                ServiceDurationMinutesSnapshot = service.DurationMinutes,
                ServicePriceSnapshot = service.Price,
                Status = AppointmentStatus.Pending,
                OwnerNotes = "Yillik kontrol"
            };

            context.AddRange(
                owner, vetUser, clinic, workingHour, service, specialty,
                vet, vetSpecialty, vetService, availability, pet, vaccination, appointment);
            await context.SaveChangesAsync();

            var loaded = await context.Appointments
                .Include(a => a.Pet).ThenInclude(p => p.Owner)
                .Include(a => a.Pet).ThenInclude(p => p.VaccinationRecords)
                .Include(a => a.Veterinarian).ThenInclude(v => v.VeterinarianSpecialties).ThenInclude(vs => vs.Specialty)
                .Include(a => a.Veterinarian).ThenInclude(v => v.VeterinarianServices)
                .Include(a => a.Veterinarian).ThenInclude(v => v.Availabilities)
                .Include(a => a.Service).ThenInclude(s => s.Clinic).ThenInclude(c => c.WorkingHours)
                .SingleAsync(a => a.Id == appointment.Id);

            Assert.Equal("Boncuk", loaded.Pet.Name);
            Assert.Equal("Ayse Yilmaz", loaded.Pet.Owner.FullName);
            Assert.Single(loaded.Pet.VaccinationRecords);
            Assert.Single(loaded.Veterinarian.VeterinarianSpecialties);
            Assert.Single(loaded.Veterinarian.VeterinarianServices);
            Assert.Single(loaded.Veterinarian.Availabilities);
            Assert.Single(loaded.Service.Clinic.WorkingHours);
            Assert.Equal(30, loaded.ServiceDurationMinutesSnapshot);
            Assert.Equal(650.50m, loaded.ServicePriceSnapshot);
            Assert.Equal(AppointmentStatus.Pending, loaded.Status);
        }
    }

    [Fact]
    public async Task DeletingUser_WithPets_IsBlockedByRestrictConstraint()
    {
        var (context, connection) = await CreateMigratedInMemorySqliteAsync();
        await using (context)
        await using (connection)
        {
            var owner = new ApplicationUser
            {
                UserName = "protected@vetconnect.local",
                Email = "protected@vetconnect.local",
                FullName = "Korunan Uye"
            };
            var pet = new Pet
            {
                Owner = owner,
                Name = "Pamuk",
                Species = "Kopek"
            };

            context.AddRange(owner, pet);
            await context.SaveChangesAsync();

            // İlişkili hayvan kaydı varken kullanıcının silinmesi veritabanı düzeyinde engellenmelidir.
            context.Users.Remove(owner);
            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task CheckConstraints_RejectInvalidAppointmentTimeRange()
    {
        var (context, connection) = await CreateMigratedInMemorySqliteAsync();
        await using (context)
        await using (connection)
        {
            var owner = new ApplicationUser { UserName = "u1@local", Email = "u1@local", FullName = "Uye 1" };
            var vetUser = new ApplicationUser { UserName = "v1@local", Email = "v1@local", FullName = "Vet 1" };
            var clinic = new Clinic { Name = "Klinik", Address = "Adres", Phone = "0264" };
            var service = new Service { Clinic = clinic, Name = "Muayene", DurationMinutes = 30, Price = 500m };
            var vet = new Veterinarian { User = vetUser, Clinic = clinic, LicenseNumber = "LIC-1" };
            var pet = new Pet { Owner = owner, Name = "Mavis", Species = "Kus" };

            context.AddRange(owner, vetUser, clinic, service, vet, pet);
            await context.SaveChangesAsync();

            var sameTime = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);
            var invalidAppointment = new Appointment
            {
                PetId = pet.Id,
                VeterinarianId = vet.Id,
                ServiceId = service.Id,
                StartTimeUtc = sameTime,
                EndTimeUtc = sameTime,
                ServiceDurationMinutesSnapshot = 30,
                ServicePriceSnapshot = 500m
            };

            context.Appointments.Add(invalidAppointment);
            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task Pet_MicrochipNumber_AllowsMultipleNullsButBlocksDuplicates()
    {
        var (context, connection) = await CreateMigratedInMemorySqliteAsync();
        await using (context)
        await using (connection)
        {
            var owner = new ApplicationUser { UserName = "chip@local", Email = "chip@local", FullName = "Uye Chip" };
            context.Users.Add(owner);
            await context.SaveChangesAsync();

            context.Pets.AddRange(
                new Pet { OwnerId = owner.Id, Name = "Kedi 1", Species = "Kedi", MicrochipNumber = null },
                new Pet { OwnerId = owner.Id, Name = "Kedi 2", Species = "Kedi", MicrochipNumber = null },
                new Pet { OwnerId = owner.Id, Name = "Kedi 3", Species = "Kedi", MicrochipNumber = "CHIP-999" });
            await context.SaveChangesAsync();

            context.Pets.Add(new Pet { OwnerId = owner.Id, Name = "Kedi 4", Species = "Kedi", MicrochipNumber = "CHIP-999" });
            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task Appointment_ConcurrencyStamp_PreventsLostUpdates()
    {
        var (context1, connection) = await CreateMigratedInMemorySqliteAsync();
        await using (connection)
        await using (context1)
        {
            var owner = new ApplicationUser { UserName = "c1@local", Email = "c1@local", FullName = "Uye C1" };
            var vetUser = new ApplicationUser { UserName = "cv1@local", Email = "cv1@local", FullName = "Vet C1" };
            var clinic = new Clinic { Name = "Klinik C", Address = "Adres", Phone = "0264" };
            var service = new Service { Clinic = clinic, Name = "Kontrol", DurationMinutes = 20, Price = 400m };
            var vet = new Veterinarian { User = vetUser, Clinic = clinic, LicenseNumber = "LIC-C1" };
            var pet = new Pet { Owner = owner, Name = "Karabas", Species = "Kopek" };

            var start = new DateTime(2026, 12, 9, 9, 0, 0, DateTimeKind.Utc);
            var appointment = new Appointment
            {
                Pet = pet,
                Veterinarian = vet,
                Service = service,
                StartTimeUtc = start,
                EndTimeUtc = start.AddMinutes(20),
                ServiceDurationMinutesSnapshot = 20,
                ServicePriceSnapshot = 400m,
                Status = AppointmentStatus.Pending
            };

            context1.AddRange(owner, vetUser, clinic, service, vet, pet, appointment);
            await context1.SaveChangesAsync();

            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite(connection)
                .Options;

            await using var context2 = new ApplicationDbContext(options);

            var copy1 = await context1.Appointments.SingleAsync(a => a.Id == appointment.Id);
            var copy2 = await context2.Appointments.SingleAsync(a => a.Id == appointment.Id);

            // İlk işlem randevuyu onaylayıp kaydeder; ConcurrencyStamp otomatik yenilenir.
            copy1.Status = AppointmentStatus.Approved;
            await context1.SaveChangesAsync();

            // İkinci işlem eski damga ile iptal etmeye çalıştığında eş zamanlılık hatası alınmalıdır.
            copy2.Status = AppointmentStatus.Cancelled;
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => context2.SaveChangesAsync());
        }
    }
}
