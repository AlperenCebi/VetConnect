
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Security;
using VetConnect.Web.Services;
using VetConnect.Web.ViewModels.Specialty;

namespace VetConnect.Web.Controllers;

[Authorize(Policy = AppPolicies.RequireAdmin)]
public class SpecialtyController : Controller
{
    private readonly SpecialtyManagementService _specialtyService;

    public SpecialtyController(
        SpecialtyManagementService specialtyService)
    {
        _specialtyService = specialtyService;
    }

    // Uzmanlıkları listeleme
    [HttpGet]
    public IActionResult Index()
    {
        var specialties = _specialtyService.GetSpecialties();

        return View(specialties);
    }

    // Uzmanlık detaylarını görüntüleme
    [HttpGet]
    public IActionResult Details(int id)
    {
        var specialty = _specialtyService.GetSpecialtyById(id);

        if (specialty == null)
        {
            return NotFound();
        }

        return View(specialty);
    }

    // Uzmanlık ekleme formunu açma
    [HttpGet]
    public IActionResult Create()
    {
        return View(new SpecialtyFormViewModel());
    }

    // Yeni uzmanlık ekleme
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Create(SpecialtyFormViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        try
        {
            _specialtyService.CreateSpecialty(model);
        }
        catch (ValidationException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);

            return View(model);
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(
                string.Empty,
                "Uzmanlık kaydedilemedi. Tekrar deneyiniz.");

            return View(model);
        }

        TempData["SuccessMessage"] =
            "Uzmanlık başarıyla oluşturuldu.";

        return RedirectToAction(nameof(Index));
    }

    // Uzmanlık düzenleme formunu açma
    [HttpGet]
    public IActionResult Edit(int id)
    {
        var specialty = _specialtyService.GetSpecialtyById(id);

        if (specialty == null)
        {
            return NotFound();
        }

        SpecialtyFormViewModel model = new SpecialtyFormViewModel();

        model.Name = specialty.Name;
        model.Description = specialty.Description;

        ViewData["SpecialtyId"] = id;

        return View(model);
    }

    // Uzmanlık bilgilerini güncelleme
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Edit(
        [FromRoute] int id,
        SpecialtyFormViewModel model)
    {
        ViewData["SpecialtyId"] = id;

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        try
        {
            bool result = _specialtyService
                .UpdateSpecialty(id, model);

            if (!result)
            {
                return NotFound();
            }
        }
        catch (ValidationException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);

            return View(model);
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(
                string.Empty,
                "Uzmanlık güncellenemedi. Tekrar deneyiniz.");

            return View(model);
        }

        TempData["SuccessMessage"] =
            "Uzmanlık başarıyla güncellendi.";

        return RedirectToAction(nameof(Index));
    }

    // Uzmanlık silme onay ekranını açma
    [HttpGet]
    public IActionResult Delete(int id)
    {
        var specialty = _specialtyService.GetSpecialtyById(id);

        if (specialty == null)
        {
            return NotFound();
        }

        return View(specialty);
    }

    // Uzmanlığı silme
    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public IActionResult DeleteConfirmed([FromRoute] int id)
    {
        try
        {
            bool result = _specialtyService.DeleteSpecialty(id);

            if (!result)
            {
                return NotFound();
            }
        }
        catch (ValidationException ex)
        {
            TempData["ErrorMessage"] = ex.Message;

            return RedirectToAction(nameof(Index));
        }
        catch (DbUpdateException)
        {
            TempData["ErrorMessage"] =
                "Uzmanlık silinemedi. Tekrar deneyiniz.";

            return RedirectToAction(nameof(Index));
        }

        TempData["SuccessMessage"] =
            "Uzmanlık başarıyla silindi.";

        return RedirectToAction(nameof(Index));
    }
}
