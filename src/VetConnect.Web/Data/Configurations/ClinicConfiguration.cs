using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VetConnect.Web.Models.Entities;

namespace VetConnect.Web.Data.Configurations;

public sealed class ClinicConfiguration : IEntityTypeConfiguration<Clinic>
{
    public void Configure(EntityTypeBuilder<Clinic> builder)
    {
        builder.Property(c => c.Name)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(c => c.Address)
            .IsRequired()
            .HasMaxLength(300);

        builder.Property(c => c.Phone)
            .IsRequired()
            .HasMaxLength(30);

        builder.Property(c => c.Email)
            .HasMaxLength(150);

        builder.Property(c => c.Description)
            .HasMaxLength(1000);

        builder.Property(c => c.TimeZoneId)
            .IsRequired()
            .HasMaxLength(64)
            .HasDefaultValue("Europe/Istanbul");
    }
}

public sealed class ClinicWorkingHourConfiguration : IEntityTypeConfiguration<ClinicWorkingHour>
{
    public void Configure(EntityTypeBuilder<ClinicWorkingHour> builder)
    {
        // Bir klinik için haftanın her günü en fazla tek bir çalışma saati kaydı bulunabilir.
        builder.HasIndex(h => new { h.ClinicId, h.DayOfWeek })
            .IsUnique();

        // Klinik kapalı değilse açılış ve kapanış saatleri zorunlu olmalı ve
        // açılış saati kapanış saatinden önce gelmelidir.
        builder.ToTable(t => t.HasCheckConstraint(
            "CK_ClinicWorkingHours_ValidRange",
            "\"IsClosed\" = 1 OR (\"OpenTime\" IS NOT NULL AND \"CloseTime\" IS NOT NULL AND \"OpenTime\" < \"CloseTime\")"));

        builder.HasOne(h => h.Clinic)
            .WithMany(c => c.WorkingHours)
            .HasForeignKey(h => h.ClinicId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ServiceConfiguration : IEntityTypeConfiguration<Service>
{
    public void Configure(EntityTypeBuilder<Service> builder)
    {
        builder.Property(s => s.Name)
            .IsRequired()
            .HasMaxLength(120);

        builder.Property(s => s.Description)
            .HasMaxLength(500);

        // SQLite decimal değerleri hassasiyet kaybı yaşamamak için TEXT olarak saklar.
        // HasPrecision ile parasal değerin iki ondalık basamak sözleşmesini açıkça belirtiyoruz.
        builder.Property(s => s.Price)
            .HasPrecision(10, 2);

        builder.HasIndex(s => new { s.ClinicId, s.Name })
            .IsUnique();

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Services_PositiveDuration", "\"DurationMinutes\" > 0");
            t.HasCheckConstraint("CK_Services_NonNegativePrice", "CAST(\"Price\" AS REAL) >= 0");
        });

        builder.HasOne(s => s.Clinic)
            .WithMany(c => c.Services)
            .HasForeignKey(s => s.ClinicId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
