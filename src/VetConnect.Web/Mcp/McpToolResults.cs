using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModelContextProtocol.Protocol;

namespace VetConnect.Web.Mcp;

// Tüm MCP araçlarının tutarlı, UTF-8 Türkçe karakter destekli ve standart CallToolResult
// yapısında başarı veya hata yanıtı döndürmesini sağlayan yardımcı sınıftır.
internal static class McpToolResponseFactory
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    public static CallToolResult Success(object payload) => new()
    {
        IsError = false,
        Content =
        [
            new TextContentBlock
            {
                Text = JsonSerializer.Serialize(payload, JsonOptions)
            }
        ]
    };

    public static CallToolResult Error(string code, string message, object? details = null) => new()
    {
        IsError = true,
        Content =
        [
            new TextContentBlock
            {
                Text = JsonSerializer.Serialize(new
                {
                    basarili = false,
                    hataKodu = code,
                    mesaj = message,
                    detay = details
                }, JsonOptions)
            }
        ]
    };
}
