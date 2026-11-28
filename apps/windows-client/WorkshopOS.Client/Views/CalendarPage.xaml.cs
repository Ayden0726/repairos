using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class CalendarPage : Page
{
    public CalendarViewModel ViewModel { get; }

    public CalendarPage()
    {
        ViewModel = App.Services.GetRequiredService<CalendarViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private async void Convert_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: AppointmentDto appt })
            await ViewModel.ConvertCommand.ExecuteAsync(appt);
    }

    private async void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: AppointmentDto appt })
            await ViewModel.CancelCommand.ExecuteAsync(appt);
    }

    private void Job_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is AgendaJobDto job)
            Frame?.Navigate(typeof(JobDetailPage), job.Id);
    }
}
