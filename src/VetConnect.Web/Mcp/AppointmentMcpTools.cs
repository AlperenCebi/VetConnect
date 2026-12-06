using System.ComponentModel;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using VetConnect.Web.Data;
using VetConnect.Web.Services;

namespace VetConnect.Web.Mcp;

// Randevu müsaitlik sorgulama ve randevu oluşturma MCP araçlarını barındırır.
// Tüm iş kuralları (çalışma saatleri, çakışma, BEGIN IMMEDIATE kilidi, fiyat/süre snapshot'ı
// ve hayvan sahipliği) doğrudan ortak IAppointmentService üzerinden yürütülür.
[McpServerToolType]
public sealed class AppointmentMcpTools
{
    private readonly IAppointmentService _appointmentService;
    private readonly ApplicationDbContext _dbContext;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly TimeProvider _timeProvider;

    public AppointmentMcpTools(
        IAppointmentService appointmentService,
        ApplicationDbContext dbContext,
        IHttpContextAccessor httpContextAccessor,
        TimeProvider timeProvider)
    {
        _appointmentService = appointmentService;
        _dbContext = dbContext;
        _httpContextAccessor = httpContextAccessor;
        _timeProvider = timeProvider;
    }

    [McpServerTool(
        Name = "uygun_saatler",
        Title = "Uygun Randevu Saatleri",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false)]
    [Description(
        "Belirli bir veteriner hizmeti ve tarih için uygun veteriner hekimleri ile boş randevu saatlerini listeler. " +
        "Salt okunurdur, veritabanında değişiklik yapmaz. " +
        "Parametreler: hizmetId (zorunlu, pozitif tam sayı), tarih (zorunlu, YYYY-MM-DD biçiminde gelecek veya bugünün tarihi), " +
        "veterinerId (isteğe bağlı, pozitif tam sayı). Geçmiş tarih veya geçersiz hizmet kimliğinde hata döner.")]
    public async Task<CallToolResult> GetAvailableSlotsAsync(
        [Description("Sorgulanacak aktif klinik hizmetinin kimliği (pozitif tam sayı, zorunlu).")] int hizmetId,
        [Description("Randevu tarihi (YYYY-MM-DD biçiminde, örn. 2026-12-07, zorunlu).")] string tarih,
        [Description("Yalnızca belirli bir veteriner hekimi filtrelemek için veteriner kimliği (isteğe bağlı).")] int? veterinerId = null,
        CancellationToken cancellationToken = default)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true)
        {
            return McpToolResponseFactory.Error("Unauthorized", "Bu MCP aracını kullanmak için oturum açmanız gerekmektedir.");
        }

        if (hizmetId <= 0)
        {
            return McpToolResponseFactory.Error("ValidationError", "Geçerli bir hizmet kimliği (hizmetId) belirtilmelidir.");
        }

        if (veterinerId.HasValue && veterinerId.Value <= 0)
        {
            return McpToolResponseFactory.Error("ValidationError", "Veteriner kimliği (veterinerId) pozitif tam sayı olmalıdır.");
        }

        if (!DateOnly.TryParseExact(tarih?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate))
        {
            return McpToolResponseFactory.Error("ValidationError", "Tarih parametresi YYYY-MM-DD biçiminde olmalıdır (ör. 2026-12-07).");
        }

        var serviceInfo = await _dbContext.Services
            .AsNoTracking()
            .Where(s => s.Id == hizmetId && s.IsActive && s.Clinic.IsActive)
            .Select(s => new
            {
                s.Id,
                s.Name,
                s.DurationMinutes,
                ClinicTimeZoneId = s.Clinic.TimeZoneId
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (serviceInfo is null)
        {
            return McpToolResponseFactory.Error("NotFound", "Seçilen aktif hizmet bulunamadı.");
        }

        var timeZone = AppointmentService.ResolveClinicTimeZone(serviceInfo.ClinicTimeZoneId);
        var clinicToday = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTimeFromUtc(_timeProvider.GetUtcNow().UtcDateTime, timeZone));

        if (parsedDate < clinicToday)
        {
            return McpToolResponseFactory.Error("ValidationError", "Geçmiş bir tarih için uygun randevu saati sorgulanamaz.");
        }

        var result = await _appointmentService.GetAvailableSlotsAsync(
            new AvailableSlotQuery
            {
                ServiceId = hizmetId,
                Date = parsedDate,
                VeterinarianId = veterinerId
            },
            cancellationToken);

        if (!result.Succeeded)
        {
            return McpToolResponseFactory.Error(
                result.StatusCode.ToString(),
                result.ErrorMessage ?? "Uygun saatler sorgulanamadı.");
        }

        // Başka müşterilere ait hiçbir randevu bilgisi dönülmez; yalnızca boş zaman dilimleri listelenir.
        var veterinarians = (result.Data ?? []).Select(v => new
        {
            veterinerId = v.VeterinarianId,
            veterinerAdi = v.VeterinarianName,
            unvan = v.Title,
            klinikAdi = v.ClinicName,
            uygunSaatler = v.Slots.Select(s => new
            {
                baslangicSaati = s.StartTimeLocal.ToString("HH:mm", CultureInfo.InvariantCulture),
                bitisSaati = s.EndTimeLocal.ToString("HH:mm", CultureInfo.InvariantCulture),
                baslangicUtc = s.StartTimeUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                bitisUtc = s.EndTimeUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
            })
        }).ToList();

        return McpToolResponseFactory.Success(new
        {
            basarili = true,
            hizmetId = serviceInfo.Id,
            hizmetAdi = serviceInfo.Name,
            hizmetSuresiDakika = serviceInfo.DurationMinutes,
            tarih = parsedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            saatDilimi = serviceInfo.ClinicTimeZoneId,
            uygunVeterinerler = veterinarians
        });
    }

    [McpServerTool(
        Name = "randevu_olustur",
        Title = "Randevu Oluştur",
        ReadOnly = false,
        Destructive = false,
        Idempotent = false,
        OpenWorld = false)]
    [Description(
        "Kimliği doğrulanmış kullanıcı adına veritabanında yeni bir randevu kaydı oluşturur (VERİ DEĞİŞTİREN İŞLEM — çağırmadan önce kullanıcı onayı alınmalıdır). " +
        "Randevu her zaman Pending (Onay Bekliyor) durumunda açılır; fiyat ve hizmet süresi sunucu tarafından veritabanından alınır. " +
        "Parametreler: hayvanId (zorunlu), hizmetId (zorunlu), veterinerId (zorunlu), " +
        "baslangicZamani (zorunlu, ISO-8601 UTC örn. 2026-12-07T07:00:00Z veya klinik yerel saati YYYY-MM-DDTHH:mm örn. 2026-12-07T10:00), " +
        "notlar (isteğe bağlı, en fazla 500 karakter). Çakışma, geçmiş tarih, yetkisiz hayvan veya uygun olmayan saatte hata döner.")]
    public async Task<CallToolResult> CreateAppointmentAsync(
        [Description("Randevu alınacak evcil hayvanın kimliği (kullanıcıya ait olmalıdır, zorunlu).")] int hayvanId,
        [Description("Seçilen aktif hizmetin kimliği (zorunlu).")] int hizmetId,
        [Description("Seçilen aktif veteriner hekimin kimliği (zorunlu).")] int veterinerId,
        [Description("Randevu başlangıç zamanı (ISO-8601 UTC '2026-12-07T07:00:00Z' veya yerel '2026-12-07T10:00', zorunlu).")] string baslangicZamani,
        [Description("Hayvan sahibinin isteğe bağlı başvuru notu (en fazla 500 karakter).")] string? notlar = null,
        CancellationToken cancellationToken = default)
    {
        // Kullanıcı kimliği asla araç parametresinden alınmaz; yalnızca ASP.NET Core Identity
        // tarafından doğrulanmış HTTP oturumundaki ClaimsPrincipal kullanılır.
        var user = _httpContextAccessor.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true)
        {
            return McpToolResponseFactory.Error("Unauthorized", "Randevu oluşturmak için oturum açmanız gerekmektedir.");
        }

        if (hayvanId <= 0 || hizmetId <= 0 || veterinerId <= 0)
        {
            return McpToolResponseFactory.Error(
                "ValidationError",
                "hayvanId, hizmetId ve veterinerId parametreleri pozitif tam sayı olmalıdır.");
        }

        var parsedStartUtc = await TryParseStartTimeToUtcAsync(hizmetId, baslangicZamani, cancellationToken);
        if (!parsedStartUtc.HasValue)
        {
            return McpToolResponseFactory.Error(
                "ValidationError",
                "baslangicZamani geçersiz. ISO-8601 UTC (ör. 2026-12-07T07:00:00Z) veya klinik yerel saati (ör. 2026-12-07T10:00) biçiminde girin.");
        }

        // MVC ve REST API ile birebir aynı CreateAppointmentAsync metodunu çağırıyoruz;
        // böylece çakışma, çalışma saati, sahiplik ve BEGIN IMMEDIATE kilidi aynen uygulanır.
        var result = await _appointmentService.CreateAppointmentAsync(
            user,
            new CreateAppointmentRequest
            {
                PetId = hayvanId,
                ServiceId = hizmetId,
                VeterinarianId = veterinerId,
                StartTimeUtc = parsedStartUtc.Value,
                OwnerNotes = notlar
            },
            cancellationToken);

        if (!result.Succeeded || result.Data is null)
        {
            return McpToolResponseFactory.Error(
                result.StatusCode.ToString(),
                result.ErrorMessage ?? "Randevu oluşturulamadı.");
        }

        var appt = result.Data;
        return McpToolResponseFactory.Success(new
        {
            basarili = true,
            randevuId = appt.Id,
            tarihSaatYerel = appt.StartTimeLocal.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            bitisSaatYerel = appt.EndTimeLocal.ToString("HH:mm", CultureInfo.InvariantCulture),
            baslangicUtc = appt.StartTimeUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            bitisUtc = appt.EndTimeUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            saatDilimi = appt.TimeZoneId,
            evcilHayvan = appt.PetName,
            veteriner = string.IsNullOrWhiteSpace(appt.VeterinarianTitle)
                ? appt.VeterinarianName
                : $"{appt.VeterinarianTitle} {appt.VeterinarianName}",
            klinik = appt.ClinicName,
            hizmet = appt.ServiceName,
            sureDakika = appt.ServiceDurationMinutesSnapshot,
            ucret = appt.ServicePriceSnapshot,
            durum = appt.Status.ToString()
        });
    }

    private async Task<DateTime?> TryParseStartTimeToUtcAsync(
        int serviceId,
        string? rawStartTime,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawStartTime))
        {
            return null;
        }

        var trimmed = rawStartTime.Trim();

        // Saat dilimi göstergesi (Z veya +/-HH:mm) içeren ISO-8601 girdisi doğrudan UTC'ye çevrilir.
        var hasExplicitOffset = trimmed.EndsWith('Z') || trimmed.EndsWith('z') ||
            (trimmed.Length > 10 && (trimmed[10..].Contains('+') || trimmed[10..].Contains('-')));

        if (hasExplicitOffset &&
            DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dto))
        {
            return dto.UtcDateTime;
        }

        string[] localFormats = ["yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss"];
        if (!DateTime.TryParseExact(trimmed, localFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var localDateTime))
        {
            return null;
        }

        var clinicTimeZoneId = await _dbContext.Services
            .AsNoTracking()
            .Where(s => s.Id == serviceId)
            .Select(s => s.Clinic.TimeZoneId)
            .SingleOrDefaultAsync(cancellationToken);

        var timeZone = AppointmentService.ResolveClinicTimeZone(clinicTimeZoneId);
        return AppointmentService.ConvertClinicLocalToUtc(
            DateOnly.FromDateTime(localDateTime),
            TimeOnly.FromDateTime(localDateTime),
            timeZone);
    }
}
