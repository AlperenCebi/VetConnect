namespace VetConnect.Web.Models.Entities;

// Kliniğin haftanın her günü için açılış-kapanış veya kapalı olma durumunu saklar.
// Randevu çakışma ve uygunluk kontrollerinde talep edilen saatin klinik çalışma aralığı
// dışına taşmasını önlemek için temel referans olarak kullanılır.
public class ClinicWorkingHour
{
    public int Id { get; set; }

    public int ClinicId { get; set; }

    public DayOfWeek DayOfWeek { get; set; }

    public TimeOnly? OpenTime { get; set; }

    public TimeOnly? CloseTime { get; set; }

    public bool IsClosed { get; set; }

    public Clinic Clinic { get; set; } = null!;
}
