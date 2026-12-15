namespace VetConnect.Web.ViewModels.Admin;

public class AdminDashboardViewModel
{
    public int ActiveVeterinarianCount { get; set; }

    public int ActivePetCount { get; set; }

    public int ActiveServiceCount { get; set; }

    public int TotalAppointmentCount { get; set; }

    public int PendingAppointmentCount { get; set; }

    public int CompletedAppointmentCount { get; set; }

    public decimal CompletedServicesFeeTotal { get; set; }
}