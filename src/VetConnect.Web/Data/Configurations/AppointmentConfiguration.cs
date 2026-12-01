using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VetConnect.Web.Models.Entities;

namespace VetConnect.Web.Data.Configurations;

public sealed class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> builder)
    {
        builder.Property(a => a.ServicePriceSnapshot)
            .HasPrecision(10, 2);

        // Enum değerlerini sayısal kod yerine metin olarak saklıyoruz;
        // bu sayede veritabanı incelemeleri okunaklı olur ve enum sırası değişse bile veri bozulmaz.
        builder.Property(a => a.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(a => a.OwnerNotes)
            .HasMaxLength(500);

        builder.Property(a => a.ExaminationNotes)
            .HasMaxLength(2000);

        builder.Property(a => a.Diagnosis)
            .HasMaxLength(500);

        builder.Property(a => a.TreatmentPlan)
            .HasMaxLength(1000);

        builder.Property(a => a.CancellationReason)
            .HasMaxLength(300);

        builder.Property(a => a.ConcurrencyStamp)
            .IsConcurrencyToken();

        // Randevu çakışma sorgularını (VeterinarianId + zaman aralığı + aktif durumlar)
        // hızlandırmak için bileşik indeks tanımlıyoruz.
        builder.HasIndex(a => new { a.VeterinarianId, a.StartTimeUtc, a.EndTimeUtc, a.Status });

        builder.HasIndex(a => new { a.PetId, a.StartTimeUtc });

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Appointments_ValidTimeRange", "\"StartTimeUtc\" < \"EndTimeUtc\"");
            t.HasCheckConstraint("CK_Appointments_PositiveDuration", "\"ServiceDurationMinutesSnapshot\" > 0");
            t.HasCheckConstraint("CK_Appointments_NonNegativePrice", "CAST(\"ServicePriceSnapshot\" AS REAL) >= 0");
        });

        builder.HasOne(a => a.Pet)
            .WithMany(p => p.Appointments)
            .HasForeignKey(a => a.PetId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(a => a.Veterinarian)
            .WithMany(v => v.Appointments)
            .HasForeignKey(a => a.VeterinarianId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(a => a.Service)
            .WithMany(s => s.Appointments)
            .HasForeignKey(a => a.ServiceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
