
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetConnect.Web.Security;
using VetConnect.Web.Services;
using VetConnect.Web.ViewModels.Clinic;

namespace VetConnect.Web.Controllers;

[Authorize(Policy = AppPolicies.RequireAdmin)]
public class ClinicController : Controller
{
    private readonly ClinicService _clinicService;

    public ClinicController(ClinicService clinicService)
    {
        _clinicService = clinicService;
    }

    // Klinik bilgileri herkes tarafından görüntülenebilir.
    [AllowAnonymous]
    [HttpGet]
    public IActionResult Index()
    {
        var clinic = _clinicService.GetClinic();

        if (clinic == null || !clinic.IsActive)
        {
            return NotFound();
        }

        return View(clinic);
    }

    // Klinik düzenleme sayfasını açar.
    [HttpGet]
    public IActionResult Edit()
    {
        var clinic = _clinicService.GetClinic();

        if (clinic == null)
        {
            return NotFound();
        }

        var model = new ClinicEditViewModel();

        model.Name = clinic.Name;
        model.Address = clinic.Address;
        model.Phone = clinic.Phone;
        model.Email = clinic.Email;
        model.Description = clinic.Description;

        return View(model);
    }

    // Düzenlenen klinik bilgilerini kaydeder.
    [HttpPost]
    public IActionResult Edit(ClinicEditViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        try
        {
            bool result = _clinicService.UpdateClinic(model);

            if (result == false)
            {
                return NotFound();
            }
        }
        catch (ValidationException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);

            return View(model);
        }

        TempData["SuccessMessage"] =
            "Klinik bilgileri başarıyla güncellendi.";

        return RedirectToAction(nameof(Edit));
    }

    // Haftalık çalışma saatleri sayfasını açar.
    [HttpGet]
    public IActionResult WorkingHours()
    {
        var model = _clinicService.GetWorkingHours();

        if (model == null)
        {
            return NotFound();
        }

        return View(model);
    }

    // Düzenlenen çalışma saatlerini kaydeder.
    [HttpPost]
    public IActionResult WorkingHours(
        ClinicWorkingHoursEditViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        try
        {
            bool result = _clinicService.UpdateWorkingHours(model);

            if (result == false)
            {
                return NotFound();
            }
        }
        catch (ValidationException ex)
        {
            // Çalışma saatleriyle ilgili iş kuralı hatalarını
            // kullanıcıya gösteriyoruz.
            ModelState.AddModelError(string.Empty, ex.Message);

            return View(model);
        }

        TempData["SuccessMessage"] =
            "Çalışma saatleri başarıyla güncellendi.";

        return RedirectToAction(nameof(WorkingHours));
    }
}
