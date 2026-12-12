
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.ViewModels.Clinic;

namespace VetConnect.Web.Services;

public class ClinicService
{
    private readonly ApplicationDbContext _context;

    public ClinicService(ApplicationDbContext context)
    {
        _context = context;
    }

    // Klinik bilgilerini çalışma saatleriyle birlikte getirir.
    public Clinic? GetClinic()
    {
        var clinic = _context.Clinics
            .AsNoTracking()
            .Include(c => c.WorkingHours)
            .SingleOrDefault();

        return clinic;
    }

    // Klinik bilgilerini günceller.
    public bool UpdateClinic(ClinicEditViewModel model)
    {
        Validator.ValidateObject(
            model,
            new ValidationContext(model),
            true);

        var clinic = _context.Clinics.SingleOrDefault();

        if (clinic == null)
        {
            return false;
        }

        // Yalnızca düzenlenmesine izin verilen alanları güncelliyoruz.
        clinic.Name = model.Name.Trim();
        clinic.Address = model.Address.Trim();
        clinic.Phone = model.Phone.Trim();
        clinic.Email = model.Email?.Trim();
        clinic.Description = model.Description?.Trim();

        _context.SaveChanges();

        return true;
    }

    // Haftanın yedi günü için çalışma saati bilgilerini getirir.
    public ClinicWorkingHoursEditViewModel? GetWorkingHours()
    {
        var clinic = GetClinic();

        if (clinic == null)
        {
            return null;
        }

        var model = new ClinicWorkingHoursEditViewModel();

        DayOfWeek[] days =
        {
            DayOfWeek.Monday,
            DayOfWeek.Tuesday,
            DayOfWeek.Wednesday,
            DayOfWeek.Thursday,
            DayOfWeek.Friday,
            DayOfWeek.Saturday,
            DayOfWeek.Sunday
        };

        foreach (var day in days)
        {
            var workingHour = clinic.WorkingHours
                .SingleOrDefault(h => h.DayOfWeek == day);

            var dayModel = new ClinicWorkingHourEditViewModel();

            dayModel.DayOfWeek = day;

            if (workingHour == null)
            {
                // Kaydı bulunmayan gün varsayılan olarak kapalıdır.
                dayModel.IsClosed = true;
                dayModel.OpenTime = null;
                dayModel.CloseTime = null;
            }
            else
            {
                dayModel.IsClosed = workingHour.IsClosed;
                dayModel.OpenTime = workingHour.OpenTime;
                dayModel.CloseTime = workingHour.CloseTime;
            }

            model.WorkingHours.Add(dayModel);
        }

        return model;
    }

    // Haftalık çalışma saatlerini günceller.
    public bool UpdateWorkingHours(
        ClinicWorkingHoursEditViewModel model)
    {
        // Haftalık formu doğruluyoruz.
        Validator.ValidateObject(
            model,
            new ValidationContext(model),
            true);

        // Her günün çalışma saatlerini ayrı ayrı doğruluyoruz.
        foreach (var day in model.WorkingHours)
        {
            Validator.ValidateObject(
                day,
                new ValidationContext(day),
                true);
        }

        // SQLite yazma kilit çakışmalarının (SQLITE_BUSY / SQLITE_LOCKED) kontrolsüz HTTP 500
        // yerine mevcut ValidationException sözleşmesiyle kullanıcıya dönmesini sağlıyoruz.
        var txResult = SqliteWriteTransactionHelper.Execute(_context, () =>
        {
            var clinic = _context.Clinics
                .Include(c => c.WorkingHours)
                .SingleOrDefault();

            if (clinic == null)
            {
                return ServiceResult.Failure(ServiceStatusCode.NotFound, "Klinik bulunamadı.");
            }

            // Kliniğe bağlı veterinerlerin ID değerlerini alıyoruz.
            List<int> veterinarianIds = _context.Clinics
                .Where(c => c.Id == clinic.Id)
                .SelectMany(c => c.Veterinarians)
                .Select(v => v.Id)
                .ToList();

            // Aktif veteriner müsaitliklerini getiriyoruz.
            var availabilities = _context.VeterinarianAvailabilities
                .Where(a => a.IsAvailable &&
                            veterinarianIds.Contains(a.VeterinarianId))
                .ToList();

            // Yeni çalışma saatlerinin veteriner vardiyalarıyla
            // uyumlu olup olmadığını kontrol ediyoruz.
            foreach (var availability in availabilities)
            {
                var hours = model.WorkingHours
                    .Single(h => h.DayOfWeek == availability.DayOfWeek);

                if (hours.IsClosed ||
                    !hours.OpenTime.HasValue ||
                    !hours.CloseTime.HasValue ||
                    availability.StartTime < hours.OpenTime.Value ||
                    availability.EndTime > hours.CloseTime.Value)
                {
                    throw new ValidationException(
                        "Yeni çalışma saatleri mevcut veteriner " +
                        "müsaitlikleriyle uyumlu değildir.");
                }
            }

            var now = DateTime.UtcNow;

            // Devam eden ve gelecekteki aktif randevuları getiriyoruz.
            var appointments = _context.Appointments
                .Where(a =>
                    veterinarianIds.Contains(a.VeterinarianId) &&
                    a.EndTimeUtc > now &&
                    (a.Status == AppointmentStatus.Pending ||
                     a.Status == AppointmentStatus.Approved))
                .ToList();

            // Randevu motoruyla aynı saat dilimi çözümlemesini (IANA <-> Windows geri dönüşlü)
            // kullanarak çalışma saati ve randevu karşılaştırmalarında tutarlılık sağlıyoruz.
            var timeZone = AppointmentService.ResolveClinicTimeZone(
                clinic.TimeZoneId);

            foreach (var appointment in appointments)
            {
                // Randevular UTC olarak saklandığı için yerel saate
                // dönüştürerek çalışma saatleriyle karşılaştırıyoruz.
                var start = TimeZoneInfo.ConvertTimeFromUtc(
                    DateTime.SpecifyKind(
                        appointment.StartTimeUtc,
                        DateTimeKind.Utc),
                    timeZone);

                var end = TimeZoneInfo.ConvertTimeFromUtc(
                    DateTime.SpecifyKind(
                        appointment.EndTimeUtc,
                        DateTimeKind.Utc),
                    timeZone);

                var hours = model.WorkingHours
                    .Single(h => h.DayOfWeek == start.DayOfWeek);

                if (hours.IsClosed ||
                    !hours.OpenTime.HasValue ||
                    !hours.CloseTime.HasValue ||
                    start.Date != end.Date ||
                    TimeOnly.FromDateTime(start) < hours.OpenTime.Value ||
                    TimeOnly.FromDateTime(end) > hours.CloseTime.Value)
                {
                    throw new ValidationException(
                        "Yeni çalışma saatleri mevcut bir randevuyla " +
                        "uyumlu değildir.");
                }
            }

            // Kontroller başarılıysa çalışma saatlerini güncelliyoruz.
            foreach (var day in model.WorkingHours)
            {
                var workingHour = clinic.WorkingHours
                    .SingleOrDefault(h => h.DayOfWeek == day.DayOfWeek);

                if (workingHour == null)
                {
                    workingHour = new ClinicWorkingHour();

                    workingHour.ClinicId = clinic.Id;
                    workingHour.DayOfWeek = day.DayOfWeek;

                    clinic.WorkingHours.Add(workingHour);
                }

                workingHour.IsClosed = day.IsClosed;

                if (day.IsClosed)
                {
                    workingHour.OpenTime = null;
                    workingHour.CloseTime = null;
                }
                else
                {
                    workingHour.OpenTime = day.OpenTime;
                    workingHour.CloseTime = day.CloseTime;
                }
            }

            _context.SaveChanges();

            return ServiceResult.Success();
        });

        if (txResult.StatusCode == ServiceStatusCode.NotFound)
        {
            return false;
        }

        if (!txResult.Succeeded)
        {
            throw new ValidationException(
                txResult.ErrorMessage ?? "Çalışma saatleri yoğun işlem nedeniyle şu an güncellenemedi. Lütfen tekrar deneyin.");
        }

        return true;
    }
}
