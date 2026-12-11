
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Security;
using VetConnect.Web.Services;
using VetConnect.Web.ViewModels.Veterinarian;

namespace VetConnect.Web.Controllers;

[Authorize(Roles = AppRoles.Admin + "," +
    AppRoles.Veterinarian + "," + AppRoles.Member)]
public class VeterinarianAvailabilityController : Controller
{
    private readonly VeterinarianAvailabilityService
        _availabilityService;

    public VeterinarianAvailabilityController(
        VeterinarianAvailabilityService availabilityService)
    {
        _availabilityService = availabilityService;
    }

    // Müsaitlik kayıtlarını listeleme.
    [HttpGet]
    public async Task<IActionResult> Index(int id)
    {
        var model = await _availabilityService
            .GetAvailabilitiesAsync(User, id);

        if (model == null)
        {
            return NotFound();
        }

        return View(model);
    }

    // Yeni müsaitlik ekleme ekranı.
    [HttpGet]
    [Authorize(Policy = AppPolicies.RequireClinicStaff)]
    public async Task<IActionResult> Create(int id)
    {
        var page = await _availabilityService
            .GetAvailabilitiesAsync(User, id);

        if (page == null)
        {
            return NotFound();
        }

        if (!page.CanManage)
        {
            return Forbid();
        }

        var model = new VeterinarianAvailabilityViewModel
        {
            VeterinarianId = id,
            VeterinarianName = page.VeterinarianName,
            IsAvailable = true
        };

        return View(model);
    }

    // Yeni müsaitliği kaydetme.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AppPolicies.RequireClinicStaff)]
    public async Task<IActionResult> Create(
        [FromRoute] int id,
        VeterinarianAvailabilityViewModel model)
    {
        return await SaveAvailabilityAsync(id, null, model);
    }

    // Müsaitlik düzenleme ekranı.
    [HttpGet]
    [Authorize(Policy = AppPolicies.RequireClinicStaff)]
    public async Task<IActionResult> Edit(
        int id, int availabilityId)
    {
        var page = await _availabilityService
            .GetAvailabilitiesAsync(User, id);

        if (page == null)
        {
            return NotFound();
        }

        if (!page.CanManage)
        {
            return Forbid();
        }

        var model = page.Availabilities
            .SingleOrDefault(a => a.Id == availabilityId);

        if (model == null)
        {
            return NotFound();
        }

        return View(model);
    }

    // Düzenlenen müsaitliği kaydetme.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AppPolicies.RequireClinicStaff)]
    public async Task<IActionResult> Edit(
        [FromRoute] int id,
        [FromQuery] int availabilityId,
        VeterinarianAvailabilityViewModel model)
    {
        return await SaveAvailabilityAsync(
            id, availabilityId, model);
    }

    // Müsaitlik silme onay ekranı.
    [HttpGet]
    [Authorize(Policy = AppPolicies.RequireClinicStaff)]
    public async Task<IActionResult> Delete(
        int id, int availabilityId)
    {
        var page = await _availabilityService
            .GetAvailabilitiesAsync(User, id);

        if (page == null)
        {
            return NotFound();
        }

        if (!page.CanManage)
        {
            return Forbid();
        }

        var model = page.Availabilities
            .SingleOrDefault(a => a.Id == availabilityId);

        if (model == null)
        {
            return NotFound();
        }

        return View(model);
    }

    // Onaylanan müsaitliği silme.
    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AppPolicies.RequireClinicStaff)]
    public async Task<IActionResult> DeleteConfirmed(
        [FromRoute] int id,
        [FromQuery] int availabilityId)
    {
        var page = await _availabilityService
            .GetAvailabilitiesAsync(User, id);

        if (page == null)
        {
            return NotFound();
        }

        if (!page.CanManage)
        {
            return Forbid();
        }

        var model = page.Availabilities
            .SingleOrDefault(a => a.Id == availabilityId);

        if (model == null)
        {
            return NotFound();
        }

        try
        {
            var result = await _availabilityService
                .DeleteAvailabilityAsync(
                    User, id, availabilityId);

            if (result.Succeeded)
            {
                TempData["SuccessMessage"] =
                    "Müsaitlik kaydı başarıyla silindi.";

                return RedirectToAction(
                    nameof(Index), new { id });
            }

            if (result.StatusCode == ServiceStatusCode.NotFound)
            {
                return NotFound();
            }

            if (result.StatusCode == ServiceStatusCode.Forbidden)
            {
                return Forbid();
            }

            AddServiceErrors(result);
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(
                string.Empty,
                "Müsaitlik kaydı silinemedi.");
        }

        return View("Delete", model);
    }

    // Ekleme ve düzenleme için ortak kayıt işlemi.
    private async Task<IActionResult> SaveAvailabilityAsync(
        int id,
        int? availabilityId,
        VeterinarianAvailabilityViewModel model)
    {
        var page = await _availabilityService
            .GetAvailabilitiesAsync(User, id);

        if (page == null)
        {
            return NotFound();
        }

        if (!page.CanManage)
        {
            return Forbid();
        }

        bool isEdit = availabilityId.HasValue;

        if (availabilityId is int existingAvailabilityId &&
            !page.Availabilities.Any(
                a => a.Id == existingAvailabilityId))
        {
            return NotFound();
        }

        model.VeterinarianId = id;
        model.VeterinarianName = page.VeterinarianName;
        model.Id = availabilityId ?? 0;

        if (ModelState.IsValid)
        {
            try
            {
                ServiceResult result;

                if (availabilityId is int editAvailabilityId)
                {
                    result = await _availabilityService
                        .UpdateAvailabilityAsync(
                            User, id,
                            editAvailabilityId, model);
                }
                else
                {
                    result = await _availabilityService
                        .CreateAvailabilityAsync(
                            User, id, model);
                }

                if (result.Succeeded)
                {
                    TempData["SuccessMessage"] = isEdit
                        ? "Müsaitlik başarıyla güncellendi."
                        : "Müsaitlik başarıyla oluşturuldu.";

                    return RedirectToAction(
                        nameof(Index), new { id });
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

                AddServiceErrors(result);
            }
            catch (DbUpdateException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Müsaitlik kaydı kaydedilemedi.");
            }
        }

        return View(isEdit ? "Edit" : "Create", model);
    }

    // Servis katmanından gelen hataları forma aktarma.
    private void AddServiceErrors(ServiceResult result)
    {
        if (result.Errors.Count == 0)
        {
            ModelState.AddModelError(
                string.Empty,
                result.ErrorMessage ?? "İşlem gerçekleştirilemedi.");

            return;
        }

        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error);
        }
    }
}
