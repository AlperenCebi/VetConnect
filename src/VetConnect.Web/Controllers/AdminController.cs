using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetConnect.Web.DTOs;
using VetConnect.Web.Security;
using VetConnect.Web.Services;

namespace VetConnect.Web.Controllers;

[Authorize(Policy = AppPolicies.RequireAdmin)]
public class AdminController : Controller
{
    private readonly AdminDashboardService _dashboardService;
    private readonly IReportService _reportService;

    public AdminController(
        AdminDashboardService dashboardService,
        IReportService reportService)
    {
        _dashboardService = dashboardService;
        _reportService = reportService;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var result = await _dashboardService.GetDashboardAsync(User);

        if (!result.Succeeded || result.Data is null)
        {
            if (result.StatusCode == ServiceStatusCode.Unauthorized)
            {
                return Challenge();
            }

            if (result.StatusCode == ServiceStatusCode.Forbidden)
            {
                return Forbid();
            }

            return StatusCode((int)result.StatusCode,
                result.ErrorMessage);
        }

        return View(result.Data);
    }

    [HttpGet]
    public async Task<IActionResult> Reports(
        DateOnly? fromDate,
        DateOnly? toDate)
    {
        var model = new ServiceReportResponseDto
        {
            FromDate = fromDate,
            ToDate = toDate
        };

        if (!ModelState.IsValid)
        {
            ModelState.AddModelError(
                string.Empty,
                "Geçerli bir tarih giriniz.");

            return View(model);
        }

        if (fromDate == DateOnly.MinValue ||
            toDate == DateOnly.MaxValue)
        {
            ModelState.AddModelError(
                string.Empty,
                "Geçerli bir tarih aralığı seçiniz.");

            return View(model);
        }

        var result = await _reportService.GetServiceReportAsync(
            User,
            fromDate,
            toDate);

        if (!result.Succeeded || result.Data is null)
        {
            if (result.StatusCode == ServiceStatusCode.Unauthorized)
            {
                return Challenge();
            }

            if (result.StatusCode == ServiceStatusCode.Forbidden)
            {
                return Forbid();
            }

            if (result.StatusCode == ServiceStatusCode.ValidationError)
            {
                ModelState.AddModelError(
                    string.Empty,
                    result.ErrorMessage ?? "Geçersiz tarih aralığı.");

                return View(model);
            }

            return StatusCode((int)result.StatusCode,
                result.ErrorMessage);
        }

        return View(result.Data);
    }

    [HttpGet]
    public async Task<IActionResult> Users()
    {
        var result = await _dashboardService.GetUsersAsync(User);

        if (!result.Succeeded || result.Data is null)
        {
            if (result.StatusCode == ServiceStatusCode.Unauthorized)
            {
                return Challenge();
            }

            if (result.StatusCode == ServiceStatusCode.Forbidden)
            {
                return Forbid();
            }

            return StatusCode(
                (int)result.StatusCode,
                result.ErrorMessage);
        }

        return View(result.Data);
    }
}