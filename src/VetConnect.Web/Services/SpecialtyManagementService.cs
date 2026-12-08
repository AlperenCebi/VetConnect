
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.ViewModels.Specialty;

namespace VetConnect.Web.Services;

public class SpecialtyManagementService
{
    private readonly ApplicationDbContext _context;

    public SpecialtyManagementService(ApplicationDbContext context)
    {
        _context = context;
    }

    // Uzmanlık alanlarını listeleme
    public List<Specialty> GetSpecialties()
    {
        return _context.Specialties
            .AsNoTracking()
            .OrderBy(s => s.Name)
            .ToList();
    }

    // ID değerine göre uzmanlık getirme
    public Specialty? GetSpecialtyById(int id)
    {
        return _context.Specialties
            .AsNoTracking()
            .FirstOrDefault(s => s.Id == id);
    }

    // Yeni uzmanlık oluşturma
    public bool CreateSpecialty(SpecialtyFormViewModel model)
    {
        Validator.ValidateObject(
            model,
            new ValidationContext(model),
            true);

        string specialtyName = model.Name.Trim();

        var specialties = _context.Specialties.ToList();

        foreach (var item in specialties)
        {
            if (string.Equals(
                item.Name,
                specialtyName,
                StringComparison.OrdinalIgnoreCase))
            {
                throw new ValidationException(
                    "Bu isimde bir uzmanlık zaten bulunmaktadır.");
            }
        }

        Specialty specialty = new Specialty();

        specialty.Name = specialtyName;
        specialty.Description = model.Description?.Trim();

        _context.Specialties.Add(specialty);

        _context.SaveChanges();

        return true;
    }

    // Uzmanlık bilgilerini güncelleme
    public bool UpdateSpecialty(
        int id, SpecialtyFormViewModel model)
    {
        Validator.ValidateObject(
            model,
            new ValidationContext(model),
            true);

        var specialty = _context.Specialties
            .FirstOrDefault(s => s.Id == id);

        if (specialty == null)
        {
            return false;
        }

        string specialtyName = model.Name.Trim();

        var specialties = _context.Specialties
            .Where(s => s.Id != id)
            .ToList();

        foreach (var item in specialties)
        {
            if (string.Equals(
                item.Name,
                specialtyName,
                StringComparison.OrdinalIgnoreCase))
            {
                throw new ValidationException(
                    "Bu isimde başka bir uzmanlık bulunmaktadır.");
            }
        }

        specialty.Name = specialtyName;
        specialty.Description = model.Description?.Trim();

        _context.SaveChanges();

        return true;
    }

    // Uzmanlık silme
    public bool DeleteSpecialty(int id)
    {
        using var transaction =
            _context.Database.BeginTransaction();

        var specialty = _context.Specialties
            .FirstOrDefault(s => s.Id == id);

        if (specialty == null)
        {
            return false;
        }

        bool hasVeterinarians = _context.VeterinarianSpecialties
            .Any(vs => vs.SpecialtyId == id);

        if (hasVeterinarians)
        {
            throw new ValidationException(
                "Veterinerlere atanmış uzmanlık alanı silinemez.");
        }

        _context.Specialties.Remove(specialty);

        _context.SaveChanges();

        transaction.Commit();

        return true;
    }
}
