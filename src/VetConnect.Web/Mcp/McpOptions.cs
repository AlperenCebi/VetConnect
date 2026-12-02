namespace VetConnect.Web.Mcp;

// MCP Streamable HTTP endpoint'i için izinli Host ve çapraz kaynak (Origin) listelerini tutar.
// Yerel loopback adresleri (localhost, 127.0.0.1, ::1) varsayılan olarak kabul edilir;
// farklı bir alan adından gelen DNS rebinding veya yetkisiz çapraz site istekleri reddedilir.
public sealed class McpOptions
{
    public const string SectionName = "Mcp";

    public List<string> AllowedHosts { get; set; } = [];

    public List<string> AllowedOrigins { get; set; } = [];
}
