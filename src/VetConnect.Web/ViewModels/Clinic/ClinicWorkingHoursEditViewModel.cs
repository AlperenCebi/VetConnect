using System.ComponentModel.DataAnnotations;

namespace VetConnect.Web.ViewModels.Clinic;

public class ClinicWorkingHoursEditViewModel : IValidatableObject
{
    public List<ClinicWorkingHourEditViewModel> WorkingHours
    { get; set; } = new();

    public IEnumerable<ValidationResult> Validate(
        ValidationContext validationContext)
    {
        // Haftanın yedi günü için çalışma bilgisi bulunmalıdır.
        if (WorkingHours.Count != 7)
        {
            yield return new ValidationResult(
                "Haftanın yedi günü için çalışma bilgisi girilmelidir.",
                new[] { nameof(WorkingHours) });
        }

        // Aynı günün birden fazla kez gönderilmesini önlüyoruz.
        if (WorkingHours.Select(h => h.DayOfWeek)
            .Distinct().Count() != WorkingHours.Count)
        {
            yield return new ValidationResult(
                "Aynı gün için birden fazla kayıt oluşturulamaz.",
                new[] { nameof(WorkingHours) });
        }

        if (WorkingHours.Any(h => !Enum.IsDefined(h.DayOfWeek)))
        {
            yield return new ValidationResult(
                "Geçersiz çalışma günü bulundu.",
                new[] { nameof(WorkingHours) });
        }
    }
}