using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace VetConnect.Web.Controllers.Api;

// Cookie tabanlı kimlik doğrulaması kullanan REST API istemcilerinin,
// POST/PUT/DELETE isteklerinde X-CSRF-TOKEN başlığıyla göndereceği
// güncel Anti-Forgery Token değerini güvenli biçimde almasını sağlar.
[Authorize]
[Route("api/antiforgery")]
public sealed class AntiforgeryApiController : ApiControllerBase
{
    private readonly IAntiforgery _antiforgery;

    public AntiforgeryApiController(IAntiforgery antiforgery)
    {
        _antiforgery = antiforgery;
    }

    [HttpGet("token")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public IActionResult GetToken()
    {
        var tokens = _antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new
        {
            headerName = "X-CSRF-TOKEN",
            token = tokens.RequestToken
        });
    }
}
