using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VetConnect.Web.Models.Entities;

namespace VetConnect.Web.Data.Configurations;

public sealed class PetConfiguration : IEntityTypeConfiguration<Pet>
{
    public void Configure(EntityTypeBuilder<Pet> builder)
    {
        builder.Property(p => p.OwnerId)
            .IsRequired();

        builder.Property(p => p.Name)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(p => p.Species)
            .IsRequired()
            .HasMaxLength(60);

        builder.Property(p => p.Breed)
            .HasMaxLength(80);

        builder.Property(p => p.Gender)
            .HasMaxLength(20);

        builder.Property(p => p.WeightKg)
            .HasPrecision(5, 2);

        builder.Property(p => p.MicrochipNumber)
            .HasMaxLength(50);

        builder.Property(p => p.Notes)
            .HasMaxLength(1000);

        builder.HasIndex(p => p.OwnerId);

        // Mikroçip numarası isteğe bağlıdır; ancak girildiğinde iki farklı hayvanda
        // aynı mikroçipin tanımlanmasını önlemek için filtrelenmiş tekil indeks kullanıyoruz.
        builder.HasIndex(p => p.MicrochipNumber)
            .IsUnique()
            .HasFilter("\"MicrochipNumber\" IS NOT NULL");

        // Kullanıcı silme girişiminin hayvan kayıtlarını ve ilişkili sağlık geçmişini
        // kontrolsüz biçimde yok etmesini engellemek için Restrict politikası uygulanır.
        builder.HasOne(p => p.Owner)
            .WithMany(u => u.Pets)
            .HasForeignKey(p => p.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class VaccinationRecordConfiguration : IEntityTypeConfiguration<VaccinationRecord>
{
    public void Configure(EntityTypeBuilder<VaccinationRecord> builder)
    {
        builder.Property(v => v.VaccineName)
            .IsRequired()
            .HasMaxLength(120);

        builder.Property(v => v.BatchNumber)
            .HasMaxLength(60);

        builder.Property(v => v.Notes)
            .HasMaxLength(500);

        builder.HasIndex(v => new { v.PetId, v.AdministeredDate });

        builder.HasOne(v => v.Pet)
            .WithMany(p => p.VaccinationRecords)
            .HasForeignKey(v => v.PetId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(v => v.Veterinarian)
            .WithMany(vet => vet.VaccinationRecords)
            .HasForeignKey(v => v.VeterinarianId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
