using Microsoft.AspNetCore.Mvc;
using VetConnect.Web.Services;

namespace VetConnect.Web.Controllers.Api;

// Tüm REST API denetleyicilerinin ortak temel sınıfıdır.
// Servis katmanından dönen ServiceResult hata kodlarını tutarlı biçimde
// RFC 7807 ProblemDetails yanıtlarına dönüştürür.
[ApiController]
[Produces("application/json")]
public abstract class ApiControllerBase : ControllerBase
{
    protected IActionResult FromServiceFailure(ServiceResult result)
    {
        var statusCode = (int)result.StatusCode;
        var title = result.StatusCode switch
        {
            ServiceStatusCode.ValidationError => "Geçersiz İstek",
            ServiceStatusCode.Unauthorized => "Kimlik Doğrulaması Gerekli",
            ServiceStatusCode.Forbidden => "Yetki Yetersiz",
            ServiceStatusCode.NotFound => "Kayıt Bulunamadı",
            ServiceStatusCode.Conflict => "Veri veya Randevu Çakışması",
            _ => "İstek İşlenemedi"
        };

        return Problem(
            statusCode: statusCode,
            title: title,
            detail: result.ErrorMessage ?? title,
            instance: HttpContext.Request.Path);
    }
}
