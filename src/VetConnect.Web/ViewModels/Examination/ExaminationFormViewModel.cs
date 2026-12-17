
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using VetConnect.Web.Models.Enums;

namespace VetConnect.Web.ViewModels.Examination;

public class ExaminationFormViewModel
{
    [BindNever]
    public int AppointmentId { get; set; }

    [BindNever]
    public string PetName { get; set; } = string.Empty;

    [BindNever]
    public string OwnerName { get; set; } = string.Empty;

    [BindNever]
    public string VeterinarianName { get; set; } = string.Empty;

    [BindNever]
    public string ServiceName { get; set; } = string.Empty;

    [BindNever]
    public DateTime StartTimeLocal { get; set; }

    [BindNever]
    public AppointmentStatus Status { get; set; }

    [StringLength(2000,
        ErrorMessage = "Muayene notları en fazla 2000 karakter olabilir.")]
    [Display(Name = "Muayene Notları")]
    public string? ExaminationNotes { get; set; }

    [StringLength(500,
        ErrorMessage = "Tanı en fazla 500 karakter olabilir.")]
    [Display(Name = "Tanı")]
    public string? Diagnosis { get; set; }

    [StringLength(1000,
        ErrorMessage = "Tedavi planı en fazla 1000 karakter olabilir.")]
    [Display(Name = "Tedavi Planı")]
    public string? TreatmentPlan { get; set; }

    [Required(ErrorMessage = "Kayıt sürümü bulunamadı.")]
    public Guid? ConcurrencyStamp { get; set; }
}
