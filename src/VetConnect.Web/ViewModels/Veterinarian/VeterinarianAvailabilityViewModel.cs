
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace VetConnect.Web.ViewModels.Veterinarian;

public class VeterinarianAvailabilityViewModel
{
    [BindNever]
    public int Id { get; set; }

    [BindNever]
    public int VeterinarianId { get; set; }

    [BindNever]
    public string VeterinarianName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Gün seçimi zorunludur.")]
    [EnumDataType(typeof(DayOfWeek),
        ErrorMessage = "Geçerli bir gün seçiniz.")]
    [Display(Name = "Gün")]
    public DayOfWeek? DayOfWeek { get; set; }

    [Required(ErrorMessage = "Başlangıç saati zorunludur.")]
    [DataType(DataType.Time)]
    [Display(Name = "Başlangıç Saati")]
    public TimeOnly? StartTime { get; set; }

    [Required(ErrorMessage = "Bitiş saati zorunludur.")]
    [DataType(DataType.Time)]
    [Display(Name = "Bitiş Saati")]
    public TimeOnly? EndTime { get; set; }

    [Display(Name = "Müsait")]
    public bool IsAvailable { get; set; } = true;
}
