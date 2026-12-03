using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.Views;

namespace WorkshopOS.Client.Services;

/// <summary>Route technicians to the bench job sheet; everyone else opens full job detail.</summary>
public static class JobNavigation
{
    public static void OpenJob(Frame? frame, string? role, string jobId)
    {
        if (frame is null || string.IsNullOrWhiteSpace(jobId)) return;
        var bench = RoleAccess.Normalize(role) is "technician" or "trainee";
        if (bench && RoleAccess.Can(role, "jobs.edit"))
            frame.Navigate(typeof(BenchJobSheetPage), jobId);
        else
            frame.Navigate(typeof(JobDetailPage), jobId);
    }

    public static bool CanOpenBenchSheet(string? role) =>
        RoleAccess.Can(role, "jobs.edit") && RoleAccess.Normalize(role) is "technician" or "trainee" or "manager" or "owner" or "admin";
}