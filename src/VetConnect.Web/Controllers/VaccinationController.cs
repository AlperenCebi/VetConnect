
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Security;
using VetConnect.Web.Services;
using VetConnect.Web.ViewModels.Vaccination;

namespace VetConnect.Web.Controllers;

[Authorize(Roles = AppRoles.Admin + "," +
    AppRoles.Veterinarian + "," + AppRoles.Member)]
public class VaccinationController : Controller
{
    private readonly VaccinationManagementService _vaccinationService;

    public VaccinationController(
        VaccinationManagementService vaccinationService)
    {
        _vaccinationService = vaccinationService;
    }

    // Aşı geçmişini listele.
    [HttpGet]
    public async Task<IActionResult> Index(int? petId = null)
    {
        var vaccinations = await _vaccinationService
            .GetVaccinationsAsync(User, petId);

        ViewBag.PetId = petId;

        return View(vaccinations);
    }

    // Yaklaşan aşıları listele.
    [HttpGet]
    public async Task<IActionResult> Upcoming(int? petId = null)
    {
        var vaccinations = await _vaccinationService
            .GetUpcomingVaccinationsAsync(User, petId);

        ViewBag.PetId = petId;

        return View(vaccinations);
    }

    // Aşı kaydının detaylarını görüntüle.
    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var model = await _vaccinationService
            .GetVaccinationByIdAsync(User, id);

        if (model == null)
        {
            return NotFound();
        }

        return View(model);
    }

    // Aşı ekleme ekranını aç.
    [HttpGet]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Veterinarian)]
    public async Task<IActionResult> Create(int? petId = null)
    {
        var model = await _vaccinationService
            .GetCreateModelAsync(User, petId);

        if (model == null)
        {
            return Forbid();
        }

        return View(model);
    }

    // Yeni aşı kaydını oluştur.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Veterinarian)]
    public async Task<IActionResult> Create(
        VaccinationCreateViewModel model)
    {
        var pageModel = await _vaccinationService
            .GetCreateModelAsync(User);

        if (pageModel == null)
        {
            return Forbid();
        }

        model.IsAdmin = pageModel.IsAdmin;
        model.Pets = pageModel.Pets;
        model.Veterinarians = pageModel.Veterinarians;

        if (!model.IsAdmin)
        {
            model.VeterinarianId = pageModel.VeterinarianId;

            ModelState.Remove(nameof(model.VeterinarianId));
        }

        if (ModelState.IsValid)
        {
            try
            {
                var result = await _vaccinationService
                    .CreateVaccinationAsync(User, model);

                if (result.Succeeded)
                {
                    TempData["SuccessMessage"] =
                        "Aşı kaydı başarıyla oluşturuldu.";

                    return RedirectToAction(nameof(Index));
                }

                var errorResponse = HandleServiceError(result);

                if (errorResponse != null)
                {
                    return errorResponse;
                }
            }
            catch (DbUpdateException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Aşı kaydı oluşturulamadı.");
            }
        }

        return View(model);
    }

    // Aşı düzenleme ekranını aç.
    [HttpGet]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Veterinarian)]
    public async Task<IActionResult> Edit(int id)
    {
        var model = await _vaccinationService
            .GetEditModelAsync(User, id);

        if (model == null)
        {
            return NotFound();
        }

        return View(model);
    }

    // Aşı bilgilerini güncelle.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Veterinarian)]
    public async Task<IActionResult> Edit(
        [FromRoute] int id,
        VaccinationFormViewModel model)
    {
        var existingModel = await _vaccinationService
            .GetEditModelAsync(User, id);

        if (existingModel == null)
        {
            return NotFound();
        }

        model.Id = id;
        model.PetName = existingModel.PetName;

        if (ModelState.IsValid)
        {
            try
            {
                var result = await _vaccinationService
                    .UpdateVaccinationAsync(User, id, model);

                if (result.Succeeded)
                {
                    TempData["SuccessMessage"] =
                        "Aşı bilgileri başarıyla güncellendi.";

                    return RedirectToAction(
                        nameof(Details), new { id });
                }

                var errorResponse = HandleServiceError(result);

                if (errorResponse != null)
                {
                    return errorResponse;
                }
            }
            catch (DbUpdateException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Aşı bilgileri güncellenemedi.");
            }
        }

        return View(model);
    }

    // Aşı silme onay ekranını aç.
    [HttpGet]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Veterinarian)]
    public async Task<IActionResult> Delete(int id)
    {
        var model = await _vaccinationService
            .GetVaccinationByIdAsync(User, id);

        if (model == null)
        {
            return NotFound();
        }

        if (!model.CanManage)
        {
            return Forbid();
        }

        return View(model);
    }

    // Onaylanan aşı kaydını sil.
    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Veterinarian)]
    public async Task<IActionResult> DeleteConfirmed(
        [FromRoute] int id)
    {
        var model = await _vaccinationService
            .GetVaccinationByIdAsync(User, id);

        if (model == null)
        {
            return NotFound();
        }

        if (!model.CanManage)
        {
            return Forbid();
        }

        try
        {
            var result = await _vaccinationService
                .DeleteVaccinationAsync(User, id);

            if (result.Succeeded)
            {
                TempData["SuccessMessage"] =
                    "Aşı kaydı başarıyla silindi.";

                return RedirectToAction(nameof(Index));
            }

            var errorResponse = HandleServiceError(result);

            if (errorResponse != null)
            {
                return errorResponse;
            }
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(
                string.Empty,
                "Aşı kaydı silinemedi.");
        }

        return View("Delete", model);
    }

    // Servis katmanından gelen hataları işle.
    private IActionResult? HandleServiceError(
        ServiceResult result)
    {
        if (result.StatusCode == ServiceStatusCode.NotFound)
        {
            return NotFound();
        }

        if (result.StatusCode == ServiceStatusCode.Forbidden)
        {
            return Forbid();
        }

        if (result.StatusCode == ServiceStatusCode.Unauthorized)
        {
            return Challenge();
        }

        if (result.Errors.Count == 0)
        {
            ModelState.AddModelError(
                string.Empty,
                result.ErrorMessage ??
                "İşlem gerçekleştirilemedi.");
        }
        else
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(
                    string.Empty, error);
            }
        }

        return null;
    }
}
