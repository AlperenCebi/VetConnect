using System.ComponentModel;
using System.Globalization;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using VetConnect.Web.Services;

namespace VetConnect.Web.Mcp;

// Kullanıcının yetkili olduğu evcil hayvanın aşı geçmişini ve yaklaşan aşılarını
// ortak IVaccinationQueryService üzerinden döndüren salt okunur MCP aracını barındırır.
[McpServerToolType]
public sealed class VaccinationMcpTools
{
    private readonly IVaccinationQueryService _vaccinationQueryService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly TimeProvider _timeProvider;

    public VaccinationMcpTools(
        IVaccinationQueryService vaccinationQueryService,
        IHttpContextAccessor httpContextAccessor,
        TimeProvider timeProvider)
    {
        _vaccinationQueryService = vaccinationQueryService;
        _httpContextAccessor = httpContextAccessor;
        _timeProvider = timeProvider;
    }

    [McpServerTool(
        Name = "asi_takvimi",
        Title = "Evcil Hayvan Aşı Takvimi",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false)]
    [Description(
        "Kimliği doğrulanmış kullanıcının erişmeye yetkili olduğu bir evcil hayvanın aşı geçmişini ve yaklaşan aşılarını listeler. " +
        "Salt okunurdur, veritabanında değişiklik yapmaz. " +
        "Parametreler: hayvanAdi (hayvan adı ile arama), hayvanId (benzersiz hayvan kimliği ile doğrudan sorgulama — aynı isimde birden fazla hayvan varsa zorunlu), " +
        "yaklasanGunSayisi (isteğe bağlı, 1-365 arası, varsayılan 30). " +
        "Başka kullanıcılara ait hayvanlar asla gösterilmez; aynı isimde birden fazla yetkili hayvan bulunursa otomatik seçim yapılmaz, seçim listesi döner.")]
    public async Task<CallToolResult> GetVaccinationScheduleAsync(
        [Description("Sorgulanacak evcil hayvanın adı (hayvanId verilmediğinde zorunlu).")] string? hayvanAdi = null,
        [Description("Benzersiz evcil hayvan kimliği (aynı isimde birden fazla hayvan olduğunda kesin seçim için kullanılır).")] int? hayvanId = null,
        [Description("Yaklaşan aşıların filtreleneceği gün aralığı (1-365 arası, varsayılan 30).")] int yaklasanGunSayisi = 30,
        CancellationToken cancellationToken = default)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true)
        {
            return McpToolResponseFactory.Error("Unauthorized", "Aşı takvimini görüntülemek için oturum açmanız gerekmektedir.");
        }

        if (yaklasanGunSayisi < 1 || yaklasanGunSayisi > 365)
        {
            return McpToolResponseFactory.Error("ValidationError", "yaklasanGunSayisi 1 ile 365 arasında olmalıdır.");
        }

        int resolvedPetId;
        string? resolvedPetName = null;

        if (hayvanId.HasValue)
        {
            if (hayvanId.Value <= 0)
            {
                return McpToolResponseFactory.Error("ValidationError", "hayvanId pozitif tam sayı olmalıdır.");
            }

            resolvedPetId = hayvanId.Value;
        }
        else if (!string.IsNullOrWhiteSpace(hayvanAdi))
        {
            // İsimle arama yalnızca oturum açmış kullanıcının yetkili olduğu hayvanlar içinde yapılır.
            var searchResult = await _vaccinationQueryService.FindAuthorizedPetsByNameAsync(
                user, hayvanAdi, cancellationToken);

            if (!searchResult.Succeeded)
            {
                return McpToolResponseFactory.Error(
                    searchResult.StatusCode.ToString(),
                    searchResult.ErrorMessage ?? "Evcil hayvan araması başarısız oldu.");
            }

            var matches = searchResult.Data ?? [];
            if (matches.Count == 0)
            {
                // Başka bir üyenin bu isimde hayvanı olup olmadığını ifşa etmemek için
                // her zaman genel "yetkili kayıt bulunamadı" yanıtı döndürüyoruz.
                return McpToolResponseFactory.Error(
                    "NotFound",
                    "Yetkili olduğunuz kayıtlar arasında bu isimde bir evcil hayvan bulunamadı.");
            }

            if (matches.Count > 1)
            {
                // Aynı isimde birden fazla yetkili hayvan bulunduğunda yanlış kaydı otomatik
                // seçmek yerine kullanıcının hayvanId ile kesin seçim yapmasını sağlıyoruz.
                return McpToolResponseFactory.Error(
                    "MultipleMatches",
                    "Aynı isimde birden fazla yetkili evcil hayvan bulundu. Lütfen hayvanId parametresi ile tekrar sorgulayın.",
                    new
                    {
                        eslesenHayvanlar = matches.Select(m => new
                        {
                            hayvanId = m.Id,
                            hayvanAdi = m.Name,
                            tur = m.Species,
                            irk = m.Breed
                        })
                    });
            }

            resolvedPetId = matches[0].Id;
            resolvedPetName = matches[0].Name;
        }
        else
        {
            return McpToolResponseFactory.Error(
                "ValidationError",
                "hayvanAdi veya hayvanId parametrelerinden en az biri belirtilmelidir.");
        }

        var historyResult = await _vaccinationQueryService.GetPetVaccinationsAsync(
            user, resolvedPetId, page: 1, pageSize: 50, cancellationToken);

        if (!historyResult.Succeeded || historyResult.Data is null)
        {
            return McpToolResponseFactory.Error(
                historyResult.StatusCode.ToString(),
                historyResult.ErrorMessage ?? "Aşı geçmişi alınamadı.");
        }

        var upcomingResult = await _vaccinationQueryService.GetUpcomingVaccinationsAsync(
            user, resolvedPetId, yaklasanGunSayisi, cancellationToken);

        if (!upcomingResult.Succeeded || upcomingResult.Data is null)
        {
            return McpToolResponseFactory.Error(
                upcomingResult.StatusCode.ToString(),
                upcomingResult.ErrorMessage ?? "Yaklaşan aşılar alınamadı.");
        }

        var clinicTz = AppointmentService.ResolveClinicTimeZone("Europe/Istanbul");
        var today = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTimeFromUtc(_timeProvider.GetUtcNow().UtcDateTime, clinicTz));
        var cutoff = today.AddDays(yaklasanGunSayisi);

        var petName = resolvedPetName
            ?? historyResult.Data.Items.FirstOrDefault()?.PetName
            ?? upcomingResult.Data.FirstOrDefault()?.PetName
            ?? $"Hayvan #{resolvedPetId}";

        string ResolveStatus(DateOnly? nextDueDate)
        {
            if (!nextDueDate.HasValue)
            {
                return "Tek Doz / Hatırlatma Yok";
            }

            if (nextDueDate.Value < today)
            {
                return "Gecikmiş";
            }

            if (nextDueDate.Value <= cutoff)
            {
                return "Yaklaşıyor";
            }

            return "Güncel";
        }

        return McpToolResponseFactory.Success(new
        {
            basarili = true,
            hayvanId = resolvedPetId,
            evcilHayvanAdi = petName,
            yaklasanGunAraligi = yaklasanGunSayisi,
            asiGecmisi = historyResult.Data.Items.Select(v => new
            {
                asiAdi = v.VaccineName,
                uygulamaTarihi = v.AdministeredDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                sonrakiDozTarihi = v.NextDueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                durum = ResolveStatus(v.NextDueDate),
                uygulayanVeteriner = v.AdministeredByVeterinarianName
            }),
            yaklasanAsilar = upcomingResult.Data.Select(u => new
            {
                asiAdi = u.VaccineName,
                uygulamaTarihi = u.AdministeredDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                sonrakiDozTarihi = u.NextDueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                kalanGun = u.DaysUntilDue,
                durum = "Yaklaşıyor"
            })
        });
    }
}
