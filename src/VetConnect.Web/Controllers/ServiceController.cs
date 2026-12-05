
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Security;
using VetConnect.Web.Services;
using VetConnect.Web.ViewModels.Service;

namespace VetConnect.Web.Controllers;

[Authorize(Policy = AppPolicies.RequireAdmin)]
public class ServiceController : Controller
{
    private readonly ServiceManagementService _serviceManagementService;

    public ServiceController(
        ServiceManagementService serviceManagementService)
    {
        _serviceManagementService = serviceManagementService;
    }

    // Hizmetleri listeleme
    [AllowAnonymous]
    [HttpGet]
    public IActionResult Index()
    {
        bool isAdmin = User.IsInRole(AppRoles.Admin);

        var services = _serviceManagementService
            .GetServices(isAdmin);

        return View(services);
    }

    // Hizmet detaylarını görüntüleme
    [AllowAnonymous]
    [HttpGet]
    public IActionResult Details(int id)
    {
        bool isAdmin = User.IsInRole(AppRoles.Admin);

        var service = _serviceManagementService
            .GetServiceById(id, isAdmin);

        if (service == null)
        {
            return NotFound();
        }

        return View(service);
    }

    // Hizmet ekleme formunu açma
    [HttpGet]
    public IActionResult Create()
    {
        return View(new ServiceFormViewModel());
    }

    // Yeni hizmet ekleme
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Create(ServiceFormViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        try
        {
            _serviceManagementService.CreateService(model);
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
                "Hizmet kaydedilemedi. Bilgileri kontrol edip tekrar deneyiniz.");

            return View(model);
        }

        TempData["SuccessMessage"] =
            "Hizmet başarıyla oluşturuldu.";

        return RedirectToAction(nameof(Index));
    }

    // Hizmet düzenleme formunu açma
    [HttpGet]
    public IActionResult Edit(int id)
    {
        var service = _serviceManagementService
            .GetServiceById(id, true);

        if (service == null)
        {
            return NotFound();
        }

        ServiceFormViewModel model = new ServiceFormViewModel();

        model.Name = service.Name;
        model.Description = service.Description;
        model.DurationMinutes = service.DurationMinutes;
        model.Price = service.Price;

        ViewData["ServiceId"] = id;

        return View(model);
    }

    // Hizmet bilgilerini güncelleme
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Edit(
        [FromRoute] int id,
        ServiceFormViewModel model)
    {
        ViewData["ServiceId"] = id;

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        try
        {
            bool result = _serviceManagementService
                .UpdateService(id, model);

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
                "Hizmet güncellenemedi. Tekrar deneyiniz.");

            return View(model);
        }

        TempData["SuccessMessage"] =
            "Hizmet başarıyla güncellendi.";

        return RedirectToAction(nameof(Index));
    }

    // Hizmet silme onay ekranını açma
    [HttpGet]
    public IActionResult Delete(int id)
    {
        var service = _serviceManagementService
            .GetServiceById(id, true);

        if (service == null)
        {
            return NotFound();
        }

        return View(service);
    }

    // Hizmeti silme veya pasifleştirme
    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public IActionResult DeleteConfirmed(int id)
    {
        try
        {
            bool result = _serviceManagementService
                .DeleteService(id);

            if (!result)
            {
                return NotFound();
            }
        }
        catch (DbUpdateException)
        {
            TempData["ErrorMessage"] =
                "Hizmet silinemedi. Tekrar deneyiniz.";

            return RedirectToAction(nameof(Index));
        }

        TempData["SuccessMessage"] =
            "Hizmet başarıyla silindi veya pasifleştirildi.";

        return RedirectToAction(nameof(Index));
    }

    // Pasif hizmeti yeniden aktifleştirme
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Activate(int id)
    {
        try
        {
            bool result = _serviceManagementService
                .ActivateService(id);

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
                "Hizmet aktifleştirilemedi.";

            return RedirectToAction(nameof(Index));
        }

        TempData["SuccessMessage"] =
            "Hizmet başarıyla aktifleştirildi.";

        return RedirectToAction(nameof(Index));
    }
}
