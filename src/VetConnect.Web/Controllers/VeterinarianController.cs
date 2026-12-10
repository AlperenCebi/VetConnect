
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Security;
using VetConnect.Web.Services;
using VetConnect.Web.ViewModels.Veterinarian;

namespace VetConnect.Web.Controllers;

[Authorize(Roles = AppRoles.Admin + "," +
                   AppRoles.Veterinarian + "," +
                   AppRoles.Member)]
public class VeterinarianController : Controller
{
    private readonly VeterinarianManagementService _vetService;
    private readonly IVeterinarianAccountService _accountService;

    public VeterinarianController(
        VeterinarianManagementService vetService,
        IVeterinarianAccountService accountService)
    {
        _vetService = vetService;
        _accountService = accountService;
    }

    // Veterinerleri listeleme
    [HttpGet]
    public IActionResult Index()
    {
        var veterinarians =
            _vetService.GetVeterinarians(User);

        return View(veterinarians);
    }

    // Veteriner detaylarını görüntüleme
    [HttpGet]
    public IActionResult Details(int id)
    {
        var veterinarian =
            _vetService.GetVeterinarianById(User, id);

        if (veterinarian == null)
        {
            return NotFound();
        }

        return View(veterinarian);
    }

    // Yeni veteriner oluşturma ekranı
    [HttpGet]
    [Authorize(Policy = AppPolicies.RequireAdmin)]
    public IActionResult Create()
    {
        return View(new VeterinarianCreateViewModel());
    }

    // Yeni veteriner hesabı oluşturma
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AppPolicies.RequireAdmin)]
    public async Task<IActionResult> Create(
        VeterinarianCreateViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        int? clinicId = _vetService.GetActiveClinicId();

        if (clinicId == null)
        {
            ModelState.AddModelError(
                string.Empty, "Aktif klinik bulunamadı.");

            return View(model);
        }

        CreateVeterinarianAccountRequest request =
            new CreateVeterinarianAccountRequest
            {
                FullName = model.FullName,
                Email = model.Email,
                Password = model.Password,
                ClinicId = clinicId.Value,
                LicenseNumber = model.LicenseNumber,
                Title = model.Title,
                Biography = model.Biography
            };

        try
        {
            var result = await _accountService
                .CreateVeterinarianAccountAsync(User, request);

            if (!result.Succeeded)
            {
                AddServiceErrors(result);
                return View(model);
            }
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(
                string.Empty,
                "Veteriner hesabı oluşturulamadı.");

            return View(model);
        }

        TempData["SuccessMessage"] =
            "Veteriner hesabı başarıyla oluşturuldu.";

        return RedirectToAction(nameof(Index));
    }

    // Veteriner düzenleme ekranı
    [HttpGet]
    [Authorize(Policy = AppPolicies.RequireAdmin)]
    public IActionResult Edit(int id)
    {
        var veterinarian =
            _vetService.GetVeterinarianById(User, id);

        if (veterinarian == null)
        {
            return NotFound();
        }

        VeterinarianEditViewModel model =
            new VeterinarianEditViewModel
            {
                FullName = veterinarian.FullName,
                LicenseNumber = veterinarian.LicenseNumber
                    ?? string.Empty,
                Title = veterinarian.Title,
                Biography = veterinarian.Biography
            };

        ViewData["VeterinarianId"] = id;

        return View(model);
    }

    // Veteriner profilini güncelleme
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AppPolicies.RequireAdmin)]
    public IActionResult Edit(
        [FromRoute] int id,
        VeterinarianEditViewModel model)
    {
        ViewData["VeterinarianId"] = id;

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        try
        {
            var result = _vetService.UpdateVeterinarian(
                User, id, model);

            if (!result.Succeeded)
            {
                if (result.StatusCode ==
                    ServiceStatusCode.NotFound)
                {
                    return NotFound();
                }

                AddServiceErrors(result);

                return View(model);
            }
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(
                string.Empty,
                "Veteriner bilgileri güncellenemedi.");

            return View(model);
        }

        TempData["SuccessMessage"] =
            "Veteriner bilgileri başarıyla güncellendi.";

        return RedirectToAction(nameof(Index));
    }

    // Mevcut kullanıcıyı ilişkilendirme ekranı
    [HttpGet]
    [Authorize(Policy = AppPolicies.RequireAdmin)]
    public IActionResult Link()
    {
        ViewData["Users"] =
            _vetService.GetLinkCandidates(User);

        return View(new VeterinarianLinkViewModel());
    }

    // Mevcut kullanıcıya veteriner profili oluşturma
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AppPolicies.RequireAdmin)]
    public async Task<IActionResult> Link(
        VeterinarianLinkViewModel model)
    {
        ViewData["Users"] =
            _vetService.GetLinkCandidates(User);

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        int? clinicId = _vetService.GetActiveClinicId();

        if (clinicId == null)
        {
            ModelState.AddModelError(
                string.Empty, "Aktif klinik bulunamadı.");

            return View(model);
        }

        LinkVeterinarianAccountRequest request =
            new LinkVeterinarianAccountRequest
            {
                UserId = model.UserId,
                ClinicId = clinicId.Value,
                LicenseNumber = model.LicenseNumber,
                Title = model.Title,
                Biography = model.Biography
            };

        try
        {
            var result = await _accountService
                .LinkExistingUserAsVeterinarianAsync(
                    User, request);

            if (!result.Succeeded)
            {
                AddServiceErrors(result);

                return View(model);
            }
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(
                string.Empty,
                "Kullanıcı ilişkilendirilemedi.");

            return View(model);
        }

        TempData["SuccessMessage"] =
            "Kullanıcı veteriner profiliyle ilişkilendirildi.";

        return RedirectToAction(nameof(Index));
    }

    // Veteriner pasifleştirme onay ekranı
    [HttpGet]
    [Authorize(Policy = AppPolicies.RequireAdmin)]
    public IActionResult Deactivate(int id)
    {
        var veterinarian =
            _vetService.GetVeterinarianById(User, id);

        if (veterinarian == null)
        {
            return NotFound();
        }

        if (!veterinarian.IsActive)
        {
            TempData["ErrorMessage"] =
                "Veteriner zaten pasif durumdadır.";

            return RedirectToAction(nameof(Index));
        }

        return View(veterinarian);
    }

    // Veteriner hesabını pasifleştirme
    [HttpPost]
    [ActionName("Deactivate")]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AppPolicies.RequireAdmin)]
    public async Task<IActionResult> DeactivateConfirmed(
        [FromRoute] int id)
    {
        try
        {
            var result = await _accountService
                .DeactivateVeterinarianAccountAsync(User, id);

            if (!result.Succeeded)
            {
                if (result.StatusCode ==
                    ServiceStatusCode.NotFound)
                {
                    return NotFound();
                }

                TempData["ErrorMessage"] =
                    result.ErrorMessage;

                return RedirectToAction(nameof(Index));
            }
        }
        catch (DbUpdateException)
        {
            TempData["ErrorMessage"] =
                "Veteriner hesabı pasifleştirilemedi.";

            return RedirectToAction(nameof(Index));
        }

        TempData["SuccessMessage"] =
            "Veteriner hesabı başarıyla pasifleştirildi.";

        return RedirectToAction(nameof(Index));
    }


    // Veterinerin uzmanlık atama ekranı
    [HttpGet]
    [Authorize(Policy = AppPolicies.RequireAdmin)]
    public IActionResult Specialties(int id)
    {
        var model = _vetService.GetSpecialtyAssignments(
            User, id);

        if (model == null)
        {
            return NotFound();
        }

        return View(model);
    }

    // Veterinerin uzmanlık atamalarını güncelleme
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AppPolicies.RequireAdmin)]
    public IActionResult Specialties(
        [FromRoute] int id,
        VeterinarianAssignmentViewModel model)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var result = _vetService
                    .UpdateSpecialtyAssignments(
                        User, id, model.SelectedIds);

                if (result.Succeeded)
                {
                    TempData["SuccessMessage"] =
                        "Veteriner uzmanlıkları başarıyla güncellendi.";

                    return RedirectToAction(
                        nameof(Details), new { id });
                }

                if (result.StatusCode ==
                    ServiceStatusCode.NotFound)
                {
                    return NotFound();
                }

                AddServiceErrors(result);
            }
            catch (DbUpdateException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Uzmanlık atamaları güncellenemedi.");
            }
        }

        var pageModel = _vetService
            .GetSpecialtyAssignments(User, id);

        if (pageModel == null)
        {
            return NotFound();
        }

        pageModel.SelectedIds = model.SelectedIds;

        foreach (var option in pageModel.Options)
        {
            option.Selected = model.SelectedIds.Contains(
                int.Parse(option.Value!));
        }

        return View(pageModel);
    }

    // Veterinerin hizmet atama ekranı
    [HttpGet]
    [Authorize(Policy = AppPolicies.RequireAdmin)]
    public IActionResult Services(int id)
    {
        var model = _vetService.GetServiceAssignments(
            User, id);

        if (model == null)
        {
            return NotFound();
        }

        return View(model);
    }

    // Veterinerin hizmet atamalarını güncelleme
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AppPolicies.RequireAdmin)]
    public IActionResult Services(
        [FromRoute] int id,
        VeterinarianAssignmentViewModel model)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var result = _vetService
                    .UpdateServiceAssignments(
                        User, id, model.SelectedIds);

                if (result.Succeeded)
                {
                    TempData["SuccessMessage"] =
                        "Veteriner hizmetleri başarıyla güncellendi.";

                    return RedirectToAction(
                        nameof(Details), new { id });
                }

                if (result.StatusCode ==
                    ServiceStatusCode.NotFound)
                {
                    return NotFound();
                }

                AddServiceErrors(result);
            }
            catch (DbUpdateException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Hizmet atamaları güncellenemedi.");
            }
        }

        var pageModel = _vetService
            .GetServiceAssignments(User, id);

        if (pageModel == null)
        {
            return NotFound();
        }

        pageModel.SelectedIds = model.SelectedIds;

        foreach (var option in pageModel.Options)
        {
            option.Selected = model.SelectedIds.Contains(
                int.Parse(option.Value!));
        }

        return View(pageModel);
    }


    // Servis katmanından gelen hataları forma aktarma
    private void AddServiceErrors(ServiceResult result)
    {
        if (result.Errors.Count == 0)
        {
            ModelState.AddModelError(
                string.Empty,
                result.ErrorMessage ?? "İşlem başarısız.");

            return;
        }

        foreach (string error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error);
        }
    }
}
