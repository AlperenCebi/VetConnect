using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Security;
using VetConnect.Web.ViewModels.Account;

namespace VetConnect.Web.Controllers;

// Üye kayıt, güvenli oturum açma, CSRF korumalı çıkış ve yetkisiz erişim akışlarını yönetir.
public sealed class AccountController : Controller
{
    private const string GenericLoginErrorMessage = "E-posta veya parola hatalı.";

    private readonly ApplicationDbContext _dbContext;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        ApplicationDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        SignInManager<ApplicationUser> signInManager,
        ILogger<AccountController> logger)
    {
        _dbContext = dbContext;
        _userManager = userManager;
        _roleManager = roleManager;
        _signInManager = signInManager;
        _logger = logger;
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Register(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToLocal(returnUrl);
        }

        ViewData["ReturnUrl"] = SanitizeReturnUrl(returnUrl);
        return View(new RegisterViewModel());
    }

    [AllowAnonymous]
    [HttpPost]
    public async Task<IActionResult> Register(RegisterViewModel model, string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = SanitizeReturnUrl(returnUrl);

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var email = model.Email.Trim();
        var fullName = model.FullName.Trim();

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = fullName,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        // Kullanıcı oluşturma ve Üye rolü atama işlemlerini tek bir veritabanı işleminde
        // yürütüyoruz. Böylece yeni kayıt olan her kullanıcı kesin olarak yalnızca Üye
        // (Member) rolü alır; istemciden gelen olası rol parametreleri dikkate alınmaz.
        await using var transaction = await _dbContext.Database.BeginTransactionAsync();

        var createResult = await _userManager.CreateAsync(user, model.Password);
        if (!createResult.Succeeded)
        {
            await transaction.RollbackAsync();
            AddIdentityErrorsToModelState(createResult.Errors);
            return View(model);
        }

        if (!await _roleManager.RoleExistsAsync(AppRoles.Member))
        {
            var createRoleResult = await _roleManager.CreateAsync(new IdentityRole(AppRoles.Member));
            if (!createRoleResult.Succeeded)
            {
                await transaction.RollbackAsync();
                ModelState.AddModelError(string.Empty, "Üyelik rolü hazırlanırken bir hata oluştu.");
                return View(model);
            }
        }

        var roleResult = await _userManager.AddToRoleAsync(user, AppRoles.Member);
        if (!roleResult.Succeeded)
        {
            await transaction.RollbackAsync();
            AddIdentityErrorsToModelState(roleResult.Errors);
            return View(model);
        }

        await transaction.CommitAsync();

        await _signInManager.SignInAsync(user, isPersistent: false);
        _logger.LogInformation("Yeni üye hesabı oluşturuldu ve oturum açıldı. UserId: {UserId}", user.Id);

        return RedirectToLocal(returnUrl);
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToLocal(returnUrl);
        }

        var model = new LoginViewModel
        {
            ReturnUrl = SanitizeReturnUrl(returnUrl)
        };

        return View(model);
    }

    [AllowAnonymous]
    [HttpPost]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        model.ReturnUrl = SanitizeReturnUrl(model.ReturnUrl);

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var email = model.Email.Trim();
        var user = await _userManager.FindByEmailAsync(email);

        // Hesabın var olup olmadığını veya pasifleştirildiğini dışarı sızdırmamak
        // (user enumeration önleme) için tek tip genel hata mesajı dönüyoruz.
        if (user is null || !user.IsActive)
        {
            ModelState.AddModelError(string.Empty, GenericLoginErrorMessage);
            return View(model);
        }

        // lockoutOnFailure: true ile ardışık başarısız denemelerde kaba kuvvet (brute-force)
        // saldırılarına karşı hesap kilitleme mekanizmasını aktif tutuyoruz.
        var signInResult = await _signInManager.PasswordSignInAsync(
            user,
            model.Password,
            model.RememberMe,
            lockoutOnFailure: true);

        if (signInResult.Succeeded)
        {
            _logger.LogInformation("Kullanıcı girişi başarılı. UserId: {UserId}", user.Id);
            return RedirectToLocal(model.ReturnUrl);
        }

        if (signInResult.IsLockedOut)
        {
            _logger.LogWarning("Çok fazla başarısız giriş denemesi nedeniyle hesap kilitlendi. UserId: {UserId}", user.Id);
            ModelState.AddModelError(
                string.Empty,
                "Çok fazla başarısız giriş denemesi nedeniyle hesabınız geçici olarak kilitlendi. Lütfen daha sonra tekrar deneyin.");
            return View(model);
        }

        ModelState.AddModelError(string.Empty, GenericLoginErrorMessage);
        return View(model);
    }

    // Çıkış işlemini yalnızca CSRF korumalı POST isteğiyle kabul ederek
    // dış sitelerin kullanıcı oturumunu zorla kapatmasını (Login/Logout CSRF) önlüyoruz.
    [Authorize]
    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return RedirectToAction(nameof(HomeController.Index), "Home");
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult AccessDenied(string? returnUrl = null)
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        ViewData["ReturnUrl"] = SanitizeReturnUrl(returnUrl);
        return View();
    }

    // Open Redirect açığını önlemek için yalnızca uygulama içi yerel adreslere
    // yönlendirme yapıyoruz; harici alan adları her zaman ana sayfaya düşürülür.
    private IActionResult RedirectToLocal(string? returnUrl)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToAction(nameof(HomeController.Index), "Home");
    }

    private string? SanitizeReturnUrl(string? returnUrl)
    {
        return !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? returnUrl
            : null;
    }

    private void AddIdentityErrorsToModelState(IEnumerable<IdentityError> errors)
    {
        var errorList = errors.ToList();
        var hasDuplicateEmail = errorList.Any(e => e.Code == nameof(IdentityErrorDescriber.DuplicateEmail));

        foreach (var error in errorList)
        {
            // E-posta aynı zamanda UserName olarak kullanıldığı için mükerrer kayıt
            // durumunda kullanıcıya aynı hatayı iki kez göstermemek adına tekilleştiriyoruz.
            if (hasDuplicateEmail && error.Code == nameof(IdentityErrorDescriber.DuplicateUserName))
            {
                continue;
            }

            ModelState.AddModelError(string.Empty, error.Description);
        }
    }
}
