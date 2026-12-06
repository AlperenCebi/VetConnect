using System.Security.Claims;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Security;
using VetConnect.Web.Services;

namespace VetConnect.Tests;

// Kaynak sahipliği ve IDOR önleme kurallarının Admin, Veteriner ve Üye rolleri için
// geliştirme sözleşmesindeki yetkilendirme matrisiyle birebir uyumlu çalıştığını doğrular.
public sealed class ResourceOwnershipServiceTests
{
    private static ClaimsPrincipal Principal(string userId, params string[] roles)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId) };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
    }

    private static async Task<(ApplicationDbContext Context, SqliteConnection Connection)> CreateContextAsync()
    {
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
    public async Task OwnershipMatrix_EnforcesMemberVeterinarianAndAdminBoundariesStrictly()
    {
        var (context, connection) = await CreateContextAsync();
        await using (context)
        await using (connection)
        {
            var adminUser = new ApplicationUser { Id = "u-admin", UserName = "admin@local", Email = "admin@local", FullName = "Admin" };
            var memberAUser = new ApplicationUser { Id = "u-member-a", UserName = "a@local", Email = "a@local", FullName = "Uye A" };
            var memberBUser = new ApplicationUser { Id = "u-member-b", UserName = "b@local", Email = "b@local", FullName = "Uye B" };
            var vet1User = new ApplicationUser { Id = "u-vet-1", UserName = "v1@local", Email = "v1@local", FullName = "Vet 1" };
            var vet2User = new ApplicationUser { Id = "u-vet-2", UserName = "v2@local", Email = "v2@local", FullName = "Vet 2" };

            var clinic = new Clinic { Name = "Merkez Klinik", Address = "Sakarya", Phone = "0264" };
            var service = new Service { Clinic = clinic, Name = "Muayene", DurationMinutes = 30, Price = 500m };

            var vet1 = new Veterinarian { User = vet1User, Clinic = clinic, LicenseNumber = "V1", IsActive = true };
            var vet2 = new Veterinarian { User = vet2User, Clinic = clinic, LicenseNumber = "V2", IsActive = true };

            var petA = new Pet { Owner = memberAUser, Name = "Pati A", Species = "Kedi", IsActive = true };
            var petB = new Pet { Owner = memberBUser, Name = "Pati B", Species = "Kopek", IsActive = true };

            var start = new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc);
            var apptPetAVet1 = new Appointment
            {
                Pet = petA,
                Veterinarian = vet1,
                Service = service,
                StartTimeUtc = start,
                EndTimeUtc = start.AddMinutes(30),
                ServiceDurationMinutesSnapshot = 30,
                ServicePriceSnapshot = 500m,
                Status = AppointmentStatus.Pending
            };

            context.AddRange(
                adminUser, memberAUser, memberBUser, vet1User, vet2User,
                clinic, service, vet1, vet2, petA, petB, apptPetAVet1);
            await context.SaveChangesAsync();

            var ownership = new ResourceOwnershipService(context);

            var admin = Principal(adminUser.Id, AppRoles.Admin);
            var memberA = Principal(memberAUser.Id, AppRoles.Member);
            var memberB = Principal(memberBUser.Id, AppRoles.Member);
            var vet1Principal = Principal(vet1User.Id, AppRoles.Veterinarian);
            var vet2Principal = Principal(vet2User.Id, AppRoles.Veterinarian);
            var anonymous = new ClaimsPrincipal(new ClaimsIdentity());

            // 1) Evcil hayvan sahipliği ve IDOR önleme
            Assert.True(await ownership.CanManagePetAsync(memberA, petA.Id));
            Assert.True(await ownership.CanViewPetAsync(memberA, petA.Id));
            Assert.False(await ownership.CanManagePetAsync(memberA, petB.Id));
            Assert.False(await ownership.CanViewPetAsync(memberA, petB.Id));
            Assert.False(await ownership.CanViewPetAsync(anonymous, petA.Id));

            // İlgili hasta kuralı: Vet 1, randevusu olan Pet A'yı okuyabilir ancak yönetemez; ilgisiz Pet B'yi okuyamaz.
            Assert.True(await ownership.CanViewPetAsync(vet1Principal, petA.Id));
            Assert.False(await ownership.CanManagePetAsync(vet1Principal, petA.Id));
            Assert.False(await ownership.CanViewPetAsync(vet1Principal, petB.Id));
            Assert.False(await ownership.CanViewPetAsync(vet2Principal, petA.Id));

            // 2) Aşı kayıtları erişimi
            Assert.True(await ownership.CanViewVaccinationRecordsAsync(memberA, petA.Id));
            Assert.False(await ownership.CanViewVaccinationRecordsAsync(memberA, petB.Id));
            Assert.False(await ownership.CanRecordVaccinationAsync(memberA, petA.Id));
            Assert.True(await ownership.CanRecordVaccinationAsync(vet1Principal, petA.Id));
            Assert.True(await ownership.CanRecordVaccinationAsync(admin, petA.Id));

            // 3) Randevu oluşturma, görüntüleme, onay/ret ve iptal
            Assert.True(await ownership.CanBookAppointmentForPetAsync(memberA, petA.Id));
            Assert.False(await ownership.CanBookAppointmentForPetAsync(memberA, petB.Id));

            Assert.True(await ownership.CanViewAppointmentAsync(memberA, apptPetAVet1.Id));
            Assert.True(await ownership.CanCancelAppointmentAsync(memberA, apptPetAVet1.Id));
            Assert.False(await ownership.CanDecideAppointmentAsync(memberA, apptPetAVet1.Id));

            Assert.False(await ownership.CanViewAppointmentAsync(memberB, apptPetAVet1.Id));
            Assert.False(await ownership.CanCancelAppointmentAsync(memberB, apptPetAVet1.Id));

            Assert.True(await ownership.CanViewAppointmentAsync(vet1Principal, apptPetAVet1.Id));
            Assert.True(await ownership.CanDecideAppointmentAsync(vet1Principal, apptPetAVet1.Id));
            Assert.False(await ownership.CanViewAppointmentAsync(vet2Principal, apptPetAVet1.Id));
            Assert.False(await ownership.CanDecideAppointmentAsync(vet2Principal, apptPetAVet1.Id));

            Assert.True(await ownership.CanDecideAppointmentAsync(admin, apptPetAVet1.Id));

            // 4) Muayene notu yalnızca randevuya atanmış aktif veterinere özeldir (Admin ve Üye dahil diğerleri giremez).
            Assert.True(await ownership.CanEditExaminationNotesAsync(vet1Principal, apptPetAVet1.Id));
            Assert.False(await ownership.CanEditExaminationNotesAsync(vet2Principal, apptPetAVet1.Id));
            Assert.False(await ownership.CanEditExaminationNotesAsync(admin, apptPetAVet1.Id));
            Assert.False(await ownership.CanEditExaminationNotesAsync(memberA, apptPetAVet1.Id));

            // 5) Veteriner müsaitlik yönetimi: Veteriner yalnızca kendi takvimini, Admin tümünü yönetebilir.
            Assert.True(await ownership.CanManageVeterinarianAvailabilityAsync(vet1Principal, vet1.Id));
            Assert.False(await ownership.CanManageVeterinarianAvailabilityAsync(vet1Principal, vet2.Id));
            Assert.True(await ownership.CanManageVeterinarianAvailabilityAsync(admin, vet2.Id));
            Assert.False(await ownership.CanManageVeterinarianAvailabilityAsync(memberA, vet1.Id));
        }
    }
}
