using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Models.Entities;

namespace VetConnect.Web.Data;

// ASP.NET Core Identity tabloları ile VetConnect alan (domain) varlıklarını
// tek bir SQLite veritabanı bağlamında yönetir.
// Tüm varlık kısıtları ve silme politikaları Configurations klasöründeki
// Fluent API sınıflarından otomatik olarak yüklenir.
public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Clinic> Clinics => Set<Clinic>();

    public DbSet<ClinicWorkingHour> ClinicWorkingHours => Set<ClinicWorkingHour>();

    public DbSet<Service> Services => Set<Service>();

    public DbSet<Veterinarian> Veterinarians => Set<Veterinarian>();

    public DbSet<Specialty> Specialties => Set<Specialty>();

    public DbSet<VeterinarianSpecialty> VeterinarianSpecialties => Set<VeterinarianSpecialty>();

    public DbSet<VeterinarianService> VeterinarianServices => Set<VeterinarianService>();

    public DbSet<VeterinarianAvailability> VeterinarianAvailabilities => Set<VeterinarianAvailability>();

    public DbSet<Pet> Pets => Set<Pet>();

    public DbSet<VaccinationRecord> VaccinationRecords => Set<VaccinationRecord>();

    public DbSet<Appointment> Appointments => Set<Appointment>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        UpdateAppointmentAuditAndConcurrency();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        UpdateAppointmentAuditAndConcurrency();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    // Randevu kaydı her güncellendiğinde güncelleme zaman damgasını ve
    // ConcurrencyStamp değerini yeniliyoruz. Böylece aynı randevu üzerinde
    // eş zamanlı çalışan iki istekten ikincisi eski damgayla güncelleme yapmaya
    // çalıştığında EF Core DbUpdateConcurrencyException fırlatarak veri ezilmesini önler.
    private void UpdateAppointmentAuditAndConcurrency()
    {
        var utcNow = DateTime.UtcNow;

        foreach (var entry in ChangeTracker.Entries<Appointment>())
        {
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAtUtc = utcNow;
                entry.Entity.ConcurrencyStamp = Guid.NewGuid();
            }
        }
    }
}
