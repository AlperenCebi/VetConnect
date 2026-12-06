
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;

namespace VetConnect.Web.Services;

public class ClinicSeedService
{
    private readonly ApplicationDbContext _context;

    public ClinicSeedService(ApplicationDbContext context)
    {
        _context = context;
    }

    public void Seed()
    {
        using var transaction = _context.Database.BeginTransaction();

        // Veritabanında gerekli tabloların bulunduğunu kontrol ediyoruz.
        int tableCount = _context.Database.SqlQueryRaw<int>(
            """
            SELECT COUNT(*) AS Value
            FROM sqlite_master
            WHERE type = 'table'
            AND name IN ('Clinics', 'ClinicWorkingHours')
            """).Single();

        if (tableCount != 2)
        {
            return;
        }

        // Klinik zaten varsa mevcut bilgileri değiştirmiyoruz.
        if (_context.Clinics.Any())
        {
            return;
        }

        Clinic clinic = new Clinic();

        clinic.Name = "VetConnect Veteriner Kliniği";
        clinic.Address = "Sakarya, Türkiye";
        clinic.Phone = "000 000 00 00";
        clinic.Description =
            "Evcil hayvanlarınız için veterinerlik ve sağlık hizmetleri.";
        clinic.TimeZoneId = "Europe/Istanbul";
        clinic.IsActive = true;

        // Haftanın yedi günü için çalışma saatlerini oluşturuyoruz.
        foreach (DayOfWeek day in Enum.GetValues<DayOfWeek>())
        {
            ClinicWorkingHour workingHour = new ClinicWorkingHour();

            workingHour.DayOfWeek = day;

            if (day == DayOfWeek.Sunday)
            {
                workingHour.IsClosed = true;
                workingHour.OpenTime = null;
                workingHour.CloseTime = null;
            }
            else if (day == DayOfWeek.Saturday)
            {
                workingHour.IsClosed = false;
                workingHour.OpenTime = new TimeOnly(9, 0);
                workingHour.CloseTime = new TimeOnly(14, 0);
            }
            else
            {
                workingHour.IsClosed = false;
                workingHour.OpenTime = new TimeOnly(9, 0);
                workingHour.CloseTime = new TimeOnly(18, 0);
            }

            clinic.WorkingHours.Add(workingHour);
        }

        _context.Clinics.Add(clinic);

        _context.SaveChanges();

        transaction.Commit();
    }
}
