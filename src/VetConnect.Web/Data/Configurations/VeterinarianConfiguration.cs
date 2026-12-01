using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VetConnect.Web.Models.Entities;

namespace VetConnect.Web.Data.Configurations;

public sealed class VeterinarianConfiguration : IEntityTypeConfiguration<Veterinarian>
{
    public void Configure(EntityTypeBuilder<Veterinarian> builder)
    {
        builder.Property(v => v.UserId)
            .IsRequired();

        builder.Property(v => v.LicenseNumber)
            .IsRequired()
            .HasMaxLength(50);

        builder.Property(v => v.Title)
            .HasMaxLength(50);

        builder.Property(v => v.Biography)
            .HasMaxLength(1000);

        builder.HasIndex(v => v.UserId)
            .IsUnique();

        builder.HasIndex(v => v.LicenseNumber)
            .IsUnique();

        // Kullanıcı kaydı silinmek istendiğinde bağlı veteriner profilinin ve geçmiş
        // randevu/aşı kayıtlarının zincirleme silinmesini engellemek için Restrict kullanıyoruz.
        builder.HasOne(v => v.User)
            .WithOne(u => u.VeterinarianProfile)
            .HasForeignKey<Veterinarian>(v => v.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(v => v.Clinic)
            .WithMany(c => c.Veterinarians)
            .HasForeignKey(v => v.ClinicId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SpecialtyConfiguration : IEntityTypeConfiguration<Specialty>
{
    public void Configure(EntityTypeBuilder<Specialty> builder)
    {
        builder.Property(s => s.Name)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(s => s.Description)
            .HasMaxLength(400);

        builder.HasIndex(s => s.Name)
            .IsUnique();
    }
}

public sealed class VeterinarianSpecialtyConfiguration : IEntityTypeConfiguration<VeterinarianSpecialty>
{
    public void Configure(EntityTypeBuilder<VeterinarianSpecialty> builder)
    {
        builder.HasKey(vs => new { vs.VeterinarianId, vs.SpecialtyId });

        builder.HasOne(vs => vs.Veterinarian)
            .WithMany(v => v.VeterinarianSpecialties)
            .HasForeignKey(vs => vs.VeterinarianId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(vs => vs.Specialty)
            .WithMany(s => s.VeterinarianSpecialties)
            .HasForeignKey(vs => vs.SpecialtyId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class VeterinarianServiceConfiguration : IEntityTypeConfiguration<VeterinarianService>
{
    public void Configure(EntityTypeBuilder<VeterinarianService> builder)
    {
        builder.HasKey(vs => new { vs.VeterinarianId, vs.ServiceId });

        builder.HasOne(vs => vs.Veterinarian)
            .WithMany(v => v.VeterinarianServices)
            .HasForeignKey(vs => vs.VeterinarianId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(vs => vs.Service)
            .WithMany(s => s.VeterinarianServices)
            .HasForeignKey(vs => vs.ServiceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class VeterinarianAvailabilityConfiguration : IEntityTypeConfiguration<VeterinarianAvailability>
{
    public void Configure(EntityTypeBuilder<VeterinarianAvailability> builder)
    {
        builder.HasIndex(a => new { a.VeterinarianId, a.DayOfWeek, a.StartTime, a.EndTime });

        builder.ToTable(t => t.HasCheckConstraint(
            "CK_VeterinarianAvailabilities_ValidRange",
            "\"StartTime\" < \"EndTime\""));

        builder.HasOne(a => a.Veterinarian)
            .WithMany(v => v.Availabilities)
            .HasForeignKey(a => a.VeterinarianId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
