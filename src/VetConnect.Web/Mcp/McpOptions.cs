namespace VetConnect.Web.Mcp;

// MCP Streamable HTTP endpoint'i için izinli çapraz kaynak (Origin) listesini tutar.
// Üretim (Production) ortamında liste varsayılan olarak boştur; yalnızca aynı kaynaklı
// (same-origin) veya açıkça yapılandırılmış güvenilir Origin başlıklarına izin verilir.
public sealed class McpOptions
{
    public const string SectionName = "Mcp";

    public List<string> AllowedOrigins { get; set; } = [];
}
