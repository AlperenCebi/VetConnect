
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Security;
using VetConnect.Web.Services;
using VetConnect.Web.ViewModels.Examination;

namespace VetConnect.Web.Controllers;

[Authorize(Roles = AppRoles.Admin + "," +
    AppRoles.Veterinarian + "," + AppRoles.Member)]
public class ExaminationController : Controller
{
    private readonly ExaminationManagementService _examinationService;

    public ExaminationController(
        ExaminationManagementService examinationService)
    {
        _examinationService = examinationService;
    }

    // Muayene kayıtlarını listele.
    [HttpGet]
    public async Task<IActionResult> Index(int? petId = null)
    {
        var examinations = await _examinationService
            .GetExaminationsAsync(User, petId);

        ViewBag.PetId = petId;

        return View(examinations);
    }

    // Muayene detaylarını görüntüle.
    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var model = await _examinationService
            .GetExaminationByIdAsync(User, id);

        if (model == null)
        {
            return NotFound();
        }

        return View(model);
    }

    // Muayene bilgisi ekleme veya düzenleme ekranı.
    [HttpGet]
    [Authorize(Roles = AppRoles.Veterinarian)]
    public async Task<IActionResult> Edit(int id)
    {
        var model = await _examinationService
            .GetEditModelAsync(User, id);

        if (model == null)
        {
            return NotFound();
        }

        return View(model);
    }

    // Muayene bilgilerini kaydet.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = AppRoles.Veterinarian)]
    public async Task<IActionResult> Edit(
        [FromRoute] int id,
        ExaminationFormViewModel model)
    {
        var existingModel = await _examinationService
            .GetEditModelAsync(User, id);

        if (existingModel == null)
        {
            return NotFound();
        }

        // Formdan değiştirilemeyecek bilgileri yeniden yükle.
        model.AppointmentId = id;
        model.PetName = existingModel.PetName;
        model.OwnerName = existingModel.OwnerName;
        model.VeterinarianName =
            existingModel.VeterinarianName;
        model.ServiceName = existingModel.ServiceName;
        model.StartTimeLocal = existingModel.StartTimeLocal;
        model.Status = existingModel.Status;

        // ConcurrencyStamp formdan geldiği haliyle korunur.

        if (ModelState.IsValid)
        {
            try
            {
                var result = await _examinationService
                    .SaveExaminationAsync(User, id, model);

                if (result.Succeeded)
                {
                    TempData["SuccessMessage"] =
                        "Muayene bilgileri başarıyla kaydedildi.";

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
                    "Muayene bilgileri kaydedilemedi.");
            }
        }

        return View(model);
    }

    // Servis hatalarını form ekranına aktar.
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
