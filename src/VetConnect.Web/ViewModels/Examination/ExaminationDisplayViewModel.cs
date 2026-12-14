
using VetConnect.Web.Models.Enums;

namespace VetConnect.Web.ViewModels.Examination;

public class ExaminationDisplayViewModel
{
    public int AppointmentId { get; set; }

    public int PetId { get; set; }

    public string PetName { get; set; } = string.Empty;

    public string OwnerName { get; set; } = string.Empty;

    public string VeterinarianName { get; set; } = string.Empty;

    public string ServiceName { get; set; } = string.Empty;

    public DateTime StartTimeLocal { get; set; }

    public AppointmentStatus Status { get; set; }

    public string? ExaminationNotes { get; set; }

    public string? Diagnosis { get; set; }

    public string? TreatmentPlan { get; set; }

    public DateTime? UpdatedAtUtc { get; set; }

    public bool CanEdit { get; set; }

    public bool HasExamination =>
        !string.IsNullOrWhiteSpace(ExaminationNotes) ||
        !string.IsNullOrWhiteSpace(Diagnosis) ||
        !string.IsNullOrWhiteSpace(TreatmentPlan);
}
