namespace VetConnect.Web.Services;

// Randevu uygun saat hesaplama adımını ve SQLite eş zamanlılık yeniden deneme
// parametrelerini merkezi ve yapılandırılabilir şekilde tutar.
// SlotStepMinutes, takvimde sunulan başlangıç saatlerinin aralığıdır (varsayılan 15 dk)
// ve seçilen hizmetin süresiyle (Service.DurationMinutes) karıştırılmamalıdır.
public sealed class AppointmentSchedulingOptions
{
    public const string SectionName = "AppointmentScheduling";

    public int SlotStepMinutes { get; set; } = 15;

    public int MaxConcurrencyRetries { get; set; } = 5;

    public int BusyRetryDelayMilliseconds { get; set; } = 25;

    public int BusyTimeoutMilliseconds { get; set; } = 5000;
}
