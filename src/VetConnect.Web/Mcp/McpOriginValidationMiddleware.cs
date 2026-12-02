using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace VetConnect.Web.Mcp;

// MCP Streamable HTTP spesifikasyonunun güvenlik gereksinimi olan Origin başlığı doğrulamasını uygular.
// Tarayıcı tabanlı DNS rebinding veya yetkisiz çapraz site isteklerinin (CSRF) yerel veya
// uzak /mcp endpoint'ine erişmesini 403 Forbidden yanıtıyla engeller.
public sealed class McpOriginValidationMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IOptions<McpOptions> _options;

    public McpOriginValidationMiddleware(RequestDelegate next, IOptions<McpOptions> options)
    {
        _next = next;
        _options = options;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/mcp") &&
            context.Request.Headers.TryGetValue("Origin", out var originValues))
        {
            var origin = originValues.ToString().Trim();
            if (!string.IsNullOrEmpty(origin) && !IsAllowedOrigin(context.Request, origin))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(
                    new ProblemDetails
                    {
                        Status = StatusCodes.Status403Forbidden,
                        Title = "Geçersiz MCP Origin",
                        Detail = "Bu kaynak (Origin) üzerinden MCP sunucusuna erişim izni bulunmamaktadır.",
                        Instance = context.Request.Path
                    },
                    options: null,
                    contentType: "application/problem+json; charset=utf-8");
                return;
            }
        }

        await _next(context);
    }

    private bool IsAllowedOrigin(HttpRequest request, string origin)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var originUri))
        {
            return false;
        }

        // Aynı şema, alan adı ve port (same-origin) her zaman güvenilirdir.
        var requestOrigin = $"{request.Scheme}://{request.Host}";
        if (string.Equals(originUri.GetLeftPart(UriPartial.Authority), requestOrigin, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Yapılandırmada açıkça tanımlı izinli Origin listesini kontrol ediyoruz.
        var normalizedOrigin = originUri.GetLeftPart(UriPartial.Authority);
        return _options.Value.AllowedOrigins.Any(allowed =>
            Uri.TryCreate(allowed, UriKind.Absolute, out var allowedUri) &&
            string.Equals(allowedUri.GetLeftPart(UriPartial.Authority), normalizedOrigin, StringComparison.OrdinalIgnoreCase));
    }
}
