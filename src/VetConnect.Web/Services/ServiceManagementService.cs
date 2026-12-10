using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using System.ComponentModel.DataAnnotations;
using VetConnect.Web.ViewModels.Service;

namespace VetConnect.Web.Services;

public class ServiceManagementService
{
    private readonly ApplicationDbContext _context;

    public ServiceManagementService(ApplicationDbContext context)
    {
        _context = context;
    }

    // Yönetici bütün hizmetleri, diğer kullanıcılar ise
    // yalnızca aktif kliniğin aktif hizmetlerini görebilir.
    public List<Service> GetServices(bool includeInactive = false)
    {
        if (includeInactive)
        {
            return _context.Services
                .AsNoTracking()
                .OrderBy(s => s.Name)
                .ToList();
        }

        return _context.Services
            .AsNoTracking()
            .Where(s => s.IsActive && s.Clinic.IsActive)
            .OrderBy(s => s.Name)
            .ToList();
    }

    // ID değerine göre ilgili hizmeti getiriyoruz.
    public Service? GetServiceById(
        int id, bool includeInactive = false)
    {
        if (includeInactive)
        {
            return _context.Services
                .AsNoTracking()
                .FirstOrDefault(s => s.Id == id);
        }

        return _context.Services
            .AsNoTracking()
            .FirstOrDefault(s => s.Id == id &&
                                 s.IsActive &&
                                 s.Clinic.IsActive);
    }

    public bool CreateService(ServiceFormViewModel model)
    {
        // Form bilgilerinin geçerli olduğunu kontrol ediyoruz.
        Validator.ValidateObject(
            model,
            new ValidationContext(model),
            true);

        var clinic = _context.Clinics.SingleOrDefault();

        if (clinic == null)
        {
            throw new ValidationException(
                "Öncelikle klinik kaydı oluşturulmalıdır.");
        }

        if (!clinic.IsActive)
        {
            throw new ValidationException(
                "Pasif kliniğe hizmet eklenemez.");
        }

        string serviceName = model.Name.Trim();

        // Aynı isimde aktif veya pasif hizmet bulunmasını önlüyoruz.
        var services = _context.Services
            .Where(s => s.ClinicId == clinic.Id)
            .ToList();

        foreach (var item in services)
        {
            if (string.Equals(
                item.Name,
                serviceName,
                StringComparison.OrdinalIgnoreCase))
            {
                throw new ValidationException(
                    "Bu isimde bir hizmet zaten bulunmaktadır.");
            }
        }

        // Validator.ValidateObject doğrulamasından sonra da nullable alanları açık null
        // kontrolüyle açarak CS8629 uyarısını güvenli biçimde gideriyoruz.
        if (model.Price is not decimal price)
        {
            throw new ValidationException("Hizmet ücreti zorunludur.");
        }

        if (model.DurationMinutes is not int durationMinutes)
        {
            throw new ValidationException("Hizmet süresi zorunludur.");
        }

        // Parasal değerlerde en fazla iki ondalık basamağa izin veriyoruz.
        if (decimal.Round(price, 2) != price)
        {
            throw new ValidationException(
                "Hizmet ücreti en fazla iki ondalık basamak içermelidir.");
        }

        Service service = new Service();

        service.ClinicId = clinic.Id;
        service.Name = serviceName;
        service.Description = model.Description?.Trim();
        service.DurationMinutes = durationMinutes;
        service.Price = price;
        service.IsActive = true;

        _context.Services.Add(service);

        _context.SaveChanges();

        return true;
    }

    public bool UpdateService(int id, ServiceFormViewModel model)
    {
        Validator.ValidateObject(
            model,
            new ValidationContext(model),
            true);

        var service = _context.Services
            .FirstOrDefault(s => s.Id == id);

        if (service == null)
        {
            return false;
        }

        string serviceName = model.Name.Trim();

        // Düzenlenen hizmetin kendisini isim kontrolüne dahil etmiyoruz.
        var services = _context.Services
            .Where(s => s.ClinicId == service.ClinicId && s.Id != id)
            .ToList();

        foreach (var item in services)
        {
            if (string.Equals(
                item.Name,
                serviceName,
                StringComparison.OrdinalIgnoreCase))
            {
                throw new ValidationException(
                    "Bu isimde başka bir hizmet bulunmaktadır.");
            }
        }

        if (model.Price is not decimal price)
        {
            throw new ValidationException("Hizmet ücreti zorunludur.");
        }

        if (model.DurationMinutes is not int durationMinutes)
        {
            throw new ValidationException("Hizmet süresi zorunludur.");
        }

        if (decimal.Round(price, 2) != price)
        {
            throw new ValidationException(
                "Hizmet ücreti en fazla iki ondalık basamak içermelidir.");
        }

        // Geçmiş randevuların süre ve ücret bilgilerini değiştirmeden
        // yalnızca hizmetin güncel bilgilerini düzenliyoruz.
        service.Name = serviceName;
        service.Description = model.Description?.Trim();
        service.DurationMinutes = durationMinutes;
        service.Price = price;

        _context.SaveChanges();

        return true;
    }

    public bool DeleteService(int id)
    {
        using var transaction = _context.Database.BeginTransaction();

        var service = _context.Services
            .FirstOrDefault(s => s.Id == id);

        if (service == null)
        {
            return false;
        }

        // Hizmete bağlı randevu bulunup bulunmadığını kontrol ediyoruz.
        bool hasAppointments = _context.Appointments
            .Any(a => a.ServiceId == id);

        // Hizmetin herhangi bir veterinerle ilişkisini kontrol ediyoruz.
        bool hasVeterinarians = _context.VeterinarianServices
            .Any(v => v.ServiceId == id);

        if (hasAppointments || hasVeterinarians)
        {
            // İlişkili kayıtların zarar görmemesi için
            // hizmeti silmek yerine pasifleştiriyoruz.
            service.IsActive = false;
        }
        else
        {
            _context.Services.Remove(service);
        }

        _context.SaveChanges();

        transaction.Commit();

        return true;
    }

    public bool ActivateService(int id)
    {
        var service = _context.Services
            .Include(s => s.Clinic)
            .FirstOrDefault(s => s.Id == id);

        if (service == null)
        {
            return false;
        }

        if (!service.Clinic.IsActive)
        {
            throw new ValidationException(
                "Pasif kliniğe ait hizmet aktifleştirilemez.");
        }

        service.IsActive = true;

        _context.SaveChanges();

        return true;
    }

}