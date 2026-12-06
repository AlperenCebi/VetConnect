namespace VetConnect.Web.DTOs;

public sealed class ServiceReportItemDto
{
    public int ServiceId { get; init; }

    public string ServiceName { get; init; } = string.Empty;

    public string ClinicName { get; init; } = string.Empty;

    public int TotalAppointmentsCount { get; init; }

    public int CompletedAppointmentsCount { get; init; }

    // Ödeme tahsilatı değil, yalnızca Completed durumundaki randevuların
    // kayıt anındaki hizmet ücreti (ServicePriceSnapshot) toplamıdır.
    public decimal CompletedServicesFeeTotal { get; init; }
}

public sealed class ServiceReportResponseDto
{
    public DateOnly? FromDate { get; init; }

    public DateOnly? ToDate { get; init; }

    public string ValuationNote { get; init; } =
        "Sistemde ödeme tahsilat modülü bulunmadığından tutarlar tahsil edilmiş gelir değil, tamamlanan randevuların kayıt anındaki hizmet ücreti (ServicePriceSnapshot) toplamıdır.";

    public int TotalAppointmentsCount { get; init; }

    public int TotalCompletedAppointmentsCount { get; init; }

    public decimal TotalCompletedServicesFee { get; init; }

    public IReadOnlyList<ServiceReportItemDto> Services { get; init; } = [];
}
