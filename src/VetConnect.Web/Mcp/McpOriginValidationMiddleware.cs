using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace VetConnect.Web.Mcp;

// MCP Streamable HTTP spesifikasyonunun güvenlik gereksinimi olan Host ve Origin başlığı
// doğrulamalarını uygular. Önce Host başlığını doğrulayarak DNS rebinding saldırılarını
// (ör. attacker.evil -> 127.0.0.1 yönlendirmesiyle same-origin kontrolünü atlatma girişimini),
// ardından Origin başlığını doğrulayarak çapraz site isteklerini (CSRF) 403 ile engeller.
public sealed class McpOriginValidationMiddleware
{
    private static readonly HashSet<string> LoopbackHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "localhost",
        "127.0.0.1",
        "::1",
        "[::1]"
    };

    private readonly RequestDelegate _next;
    private readonly IOptions<McpOptions> _options;

    public McpOriginValidationMiddleware(RequestDelegate next, IOptions<McpOptions> options)
    {
        _next = next;
        _options = options;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/mcp"))
        {
            // 1) DNS rebinding koruması: Origin başlığı olmasa bile /mcp isteklerinin Host
            // başlığı yalnızca yerel loopback veya Mcp:AllowedHosts listesindeki güvenilir
            // alan adlarıyla eşleşmelidir (wildcard '*' hiçbir zaman kabul edilmez).
            if (!IsAllowedHost(context.Request.Host))
            {
                await WriteForbiddenProblemAsync(
                    context,
                    "Geçersiz MCP Host",
                    "Bu Host başlığı üzerinden MCP sunucusuna erişim izni bulunmamaktadır.");
                return;
            }

            // 2) Çapraz kaynak (CSRF) koruması: Origin başlığı gönderildiyse boş olmamalı
            // ve ya doğrulanmış Host ile same-origin olmalı ya da Mcp:AllowedOrigins içinde bulunmalıdır.
            if (context.Request.Headers.TryGetValue("Origin", out var originValues))
            {
                var origin = originValues.ToString().Trim();
                if (string.IsNullOrEmpty(origin) || !IsAllowedOrigin(context.Request, origin))
                {
                    await WriteForbiddenProblemAsync(
                        context,
                        "Geçersiz MCP Origin",
                        "Bu kaynak (Origin) üzerinden MCP sunucusuna erişim izni bulunmamaktadır.");
                    return;
                }
            }
        }

        await _next(context);
    }

    private bool IsAllowedHost(HostString requestHost)
    {
        if (!requestHost.HasValue || string.IsNullOrWhiteSpace(requestHost.Host))
        {
            return false;
        }

        var host = requestHost.Host.Trim();
        if (LoopbackHosts.Contains(host))
        {
            return true;
        }

        return _options.Value.AllowedHosts.Any(allowed =>
        {
            var normalized = allowed?.Trim();
            return !string.IsNullOrWhiteSpace(normalized) &&
                   normalized != "*" &&
                   string.Equals(normalized, host, StringComparison.OrdinalIgnoreCase);
        });
    }

    private bool IsAllowedOrigin(HttpRequest request, string origin)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var originUri))
        {
            return false;
        }

        // Host başlığı yukarıda doğrulandığı için artık same-origin karşılaştırması güvenlidir.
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

    private static Task WriteForbiddenProblemAsync(HttpContext context, string title, string detail)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return context.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = title,
                Detail = detail,
                Instance = context.Request.Path
            },
            options: null,
            contentType: "application/problem+json; charset=utf-8");
    }
}
