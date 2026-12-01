namespace VetConnect.Web.Models.Enums;

// Randevunun yaşam döngüsündeki durumları tanımlar.
// Pending ve Approved durumları veterinerin ilgili zaman aralığını aktif olarak bloklar;
// Rejected ve Cancelled durumları ise kaydı silmeden denetim izini korur ve zaman dilimini serbest bırakır.
public enum AppointmentStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Completed = 3,
    Cancelled = 4
}
