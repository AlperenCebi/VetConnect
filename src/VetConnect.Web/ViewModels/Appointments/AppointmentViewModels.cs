using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Services;

namespace VetConnect.Web.ViewModels.Appointments;

public sealed class AppointmentIndexViewModel
{
    public IReadOnlyList<AppointmentDetailsDto> Appointments { get; init; } = [];

    public AppointmentStatus? SelectedStatus { get; init; }

    public bool CanCreateAppointment { get; init; }
}

// Randevu oluşturma formunda yalnızca kullanıcının seçebileceği alanlar yer alır.
// Fiyat, hizmet süresi ve başlangıç durumu (Pending) bilinçli olarak form modeline alınmaz;
// istemci tarafından manipüle edilmeye çalışılsa dahi sunucuda veritabanından hesaplanır.
public sealed class CreateAppointmentViewModel
{
    [Required(ErrorMessage = "Evcil hayvan seçimi zorunludur.")]
    [Range(1, int.MaxValue, ErrorMessage = "Lütfen geçerli bir evcil hayvan seçin.")]
    [Display(Name = "Evcil Hayvan")]
    public int PetId { get; set; }

    [Required(ErrorMessage = "Hizmet seçimi zorunludur.")]
    [Range(1, int.MaxValue, ErrorMessage = "Lütfen geçerli bir hizmet seçin.")]
    [Display(Name = "Hizmet")]
    public int ServiceId { get; set; }

    [Required(ErrorMessage = "Veteriner hekim seçimi zorunludur.")]
    [Range(1, int.MaxValue, ErrorMessage = "Lütfen geçerli bir veteriner hekim seçin.")]
    [Display(Name = "Veteriner Hekim")]
    public int VeterinarianId { get; set; }

    [Required(ErrorMessage = "Randevu tarihi zorunludur.")]
    [DataType(DataType.Date)]
    [Display(Name = "Tarih")]
    public DateOnly Date { get; set; }

    [Required(ErrorMessage = "Randevu saati zorunludur.")]
    [RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d$", ErrorMessage = "Saat formatı SS:dd biçiminde olmalıdır (ör. 09:30).")]
    [Display(Name = "Saat")]
    public string StartTimeLocal { get; set; } = string.Empty;

    [MaxLength(500, ErrorMessage = "Not alanı en fazla 500 karakter olabilir.")]
    [Display(Name = "Başvuru Notu (İsteğe Bağlı)")]
    public string? OwnerNotes { get; set; }

    [BindNever]
    public IReadOnlyList<SelectListItem> Pets { get; set; } = [];

    [BindNever]
    public IReadOnlyList<SelectListItem> Services { get; set; } = [];

    [BindNever]
    public IReadOnlyList<AvailableVeterinarianSlotsDto> AvailableVeterinarians { get; set; } = [];
}

public sealed class EditAppointmentViewModel
{
    public int Id { get; set; }

    [BindNever]
    public string PetName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Hizmet seçimi zorunludur.")]
    [Range(1, int.MaxValue, ErrorMessage = "Lütfen geçerli bir hizmet seçin.")]
    [Display(Name = "Hizmet")]
    public int ServiceId { get; set; }

    [Required(ErrorMessage = "Veteriner hekim seçimi zorunludur.")]
    [Range(1, int.MaxValue, ErrorMessage = "Lütfen geçerli bir veteriner hekim seçin.")]
    [Display(Name = "Veteriner Hekim")]
    public int VeterinarianId { get; set; }

    [Required(ErrorMessage = "Randevu tarihi zorunludur.")]
    [DataType(DataType.Date)]
    [Display(Name = "Tarih")]
    public DateOnly Date { get; set; }

    [Required(ErrorMessage = "Randevu saati zorunludur.")]
    [RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d$", ErrorMessage = "Saat formatı SS:dd biçiminde olmalıdır (ör. 09:30).")]
    [Display(Name = "Saat")]
    public string StartTimeLocal { get; set; } = string.Empty;

    [MaxLength(500, ErrorMessage = "Not alanı en fazla 500 karakter olabilir.")]
    [Display(Name = "Başvuru Notu (İsteğe Bağlı)")]
    public string? OwnerNotes { get; set; }

    [BindNever]
    public IReadOnlyList<SelectListItem> Services { get; set; } = [];

    [BindNever]
    public IReadOnlyList<AvailableVeterinarianSlotsDto> AvailableVeterinarians { get; set; } = [];
}

public sealed class AppointmentReasonViewModel
{
    [MaxLength(300, ErrorMessage = "Gerekçe en fazla 300 karakter olabilir.")]
    [Display(Name = "Gerekçe (İsteğe Bağlı)")]
    public string? Reason { get; set; }
}
