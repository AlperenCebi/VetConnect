
using System.ComponentModel.DataAnnotations;

namespace VetConnect.Web.ViewModels.Clinic;

public class ClinicWorkingHourEditViewModel : IValidatableObject
{
    [Display(Name = "Gün")]
    public DayOfWeek DayOfWeek { get; set; }

    [Display(Name = "Açılış Saati")]
    [DataType(DataType.Time)]
    public TimeOnly? OpenTime { get; set; }

    [Display(Name = "Kapanış Saati")]
    [DataType(DataType.Time)]
    public TimeOnly? CloseTime { get; set; }

    [Display(Name = "Kapalı")]
    public bool IsClosed { get; set; }

    public IEnumerable<ValidationResult> Validate(
        ValidationContext validationContext)
    {
        if (!Enum.IsDefined(DayOfWeek))
        {
            yield return new ValidationResult(
                "Geçersiz çalışma günü.",
                new[] { nameof(DayOfWeek) });
        }

        // Klinik kapalıysa açılış ve kapanış saati zorunlu değildir.
        if (IsClosed)
        {
            yield break;
        }

        if (!OpenTime.HasValue)
        {
            yield return new ValidationResult(
                "Açılış saati zorunludur.",
                new[] { nameof(OpenTime) });
        }

        if (!CloseTime.HasValue)
        {
            yield return new ValidationResult(
                "Kapanış saati zorunludur.",
                new[] { nameof(CloseTime) });
        }

        // Geçersiz çalışma aralıklarının kaydedilmesini önlüyoruz.
        if (OpenTime.HasValue && CloseTime.HasValue &&
            OpenTime.Value >= CloseTime.Value)
        {
            yield return new ValidationResult(
                "Kapanış saati açılış saatinden sonra olmalıdır.",
                new[] { nameof(CloseTime) });
        }
    }
}
