
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Security;
using VetConnect.Web.Services;
using VetConnect.Web.ViewModels.Pet;

namespace VetConnect.Web.Controllers;

[Authorize(Roles = AppRoles.Admin + "," +
    AppRoles.Veterinarian + "," + AppRoles.Member)]
public class PetController : Controller
{
    private readonly PetManagementService _petService;

    public PetController(PetManagementService petService)
    {
        _petService = petService;
    }

    // Evcil hayvanları listeleme.
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var pets = await _petService.GetPetsAsync(User);

        return View(pets);
    }

    // Evcil hayvan detaylarını görüntüleme.
    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var model = await _petService
            .GetPetByIdAsync(User, id);

        if (model == null)
        {
            return NotFound();
        }

        return View(model);
    }

    // Yeni evcil hayvan ekleme ekranı.
    [HttpGet]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Member)]
    public async Task<IActionResult> Create()
    {
        var model = await _petService
            .GetCreateModelAsync(User);

        if (model == null)
        {
            return Forbid();
        }

        return View(model);
    }

    // Yeni evcil hayvan kaydetme.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Member)]
    public async Task<IActionResult> Create(
        PetCreateViewModel model)
    {
        var pageModel = await _petService
            .GetCreateModelAsync(User);

        if (pageModel == null)
        {
            return Forbid();
        }

        model.IsAdmin = pageModel.IsAdmin;
        model.Owners = pageModel.Owners;

        if (!model.IsAdmin)
        {
            model.OwnerId = pageModel.OwnerId;
        }

        if (ModelState.IsValid)
        {
            try
            {
                var result = await _petService
                    .CreatePetAsync(User, model);

                if (result.Succeeded)
                {
                    TempData["SuccessMessage"] =
                        "Evcil hayvan başarıyla kaydedildi.";

                    return RedirectToAction(nameof(Index));
                }

                if (result.StatusCode ==
                    ServiceStatusCode.Forbidden)
                {
                    return Forbid();
                }

                if (result.StatusCode ==
                    ServiceStatusCode.Unauthorized)
                {
                    return Challenge();
                }

                AddServiceErrors(result);
            }
            catch (DbUpdateException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Evcil hayvan kaydedilemedi.");
            }
        }

        return View(model);
    }

    // Evcil hayvan düzenleme ekranı.
    [HttpGet]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Member)]
    public async Task<IActionResult> Edit(int id)
    {
        var model = await _petService
            .GetEditModelAsync(User, id);

        if (model == null)
        {
            return NotFound();
        }

        return View(model);
    }

    // Evcil hayvan bilgilerini güncelleme.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Member)]
    public async Task<IActionResult> Edit(
        [FromRoute] int id,
        PetFormViewModel model)
    {
        var existingModel = await _petService
            .GetEditModelAsync(User, id);

        if (existingModel == null)
        {
            return NotFound();
        }

        model.Id = id;

        if (ModelState.IsValid)
        {
            try
            {
                var result = await _petService
                    .UpdatePetAsync(User, id, model);

                if (result.Succeeded)
                {
                    TempData["SuccessMessage"] =
                        "Evcil hayvan bilgileri güncellendi.";

                    return RedirectToAction(
                        nameof(Details), new { id });
                }

                if (result.StatusCode ==
                    ServiceStatusCode.NotFound)
                {
                    return NotFound();
                }

                if (result.StatusCode ==
                    ServiceStatusCode.Forbidden)
                {
                    return Forbid();
                }

                if (result.StatusCode ==
                    ServiceStatusCode.Unauthorized)
                {
                    return Challenge();
                }

                AddServiceErrors(result);
            }
            catch (DbUpdateException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Evcil hayvan bilgileri güncellenemedi.");
            }
        }

        return View(model);
    }

    // Evcil hayvan pasifleştirme onay ekranı.
    [HttpGet]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Member)]
    public async Task<IActionResult> Deactivate(int id)
    {
        var model = await _petService
            .GetPetByIdAsync(User, id);

        if (model == null)
        {
            return NotFound();
        }

        if (!model.CanManage)
        {
            return Forbid();
        }

        if (!model.IsActive)
        {
            return RedirectToAction(
                nameof(Details), new { id });
        }

        return View(model);
    }

    // Onaylanan evcil hayvanı pasifleştirme.
    [HttpPost]
    [ActionName("Deactivate")]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Member)]
    public async Task<IActionResult> DeactivateConfirmed(
        [FromRoute] int id)
    {
        var model = await _petService
            .GetPetByIdAsync(User, id);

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
            var result = await _petService
                .DeactivatePetAsync(User, id);

            if (result.Succeeded)
            {
                TempData["SuccessMessage"] =
                    "Evcil hayvan başarıyla pasifleştirildi.";

                return RedirectToAction(nameof(Index));
            }

            if (result.StatusCode ==
                ServiceStatusCode.NotFound)
            {
                return NotFound();
            }

            if (result.StatusCode ==
                ServiceStatusCode.Forbidden)
            {
                return Forbid();
            }

            if (result.StatusCode ==
                ServiceStatusCode.Unauthorized)
            {
                return Challenge();
            }

            AddServiceErrors(result);
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(
                string.Empty,
                "Evcil hayvan pasifleştirilemedi.");
        }

        return View("Deactivate", model);
    }

    // Servis katmanından gelen hataları forma aktar.
    private void AddServiceErrors(ServiceResult result)
    {
        if (result.Errors.Count == 0)
        {
            ModelState.AddModelError(
                string.Empty,
                result.ErrorMessage ??
                "İşlem gerçekleştirilemedi.");

            return;
        }

        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(
                string.Empty, error);
        }
    }
}
