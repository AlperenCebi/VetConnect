namespace VetConnect.Web.Models.Entities;

// Veteriner hekimin haftalık çalışma ve müsaitlik dilimlerini saklar.
// Aynı gün içinde birden fazla vardiya (ör. sabah 09:00-12:00 ve öğleden sonra 13:30-17:30)
// tanımlanabilmesi için gün bazında tekil kısıt yerine zaman aralığı bazlı indeks kullanılır.
public class VeterinarianAvailability
{
    public int Id { get; set; }

    public int VeterinarianId { get; set; }

    public DayOfWeek DayOfWeek { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }

    public bool IsAvailable { get; set; } = true;

    public Veterinarian Veterinarian { get; set; } = null!;
}
