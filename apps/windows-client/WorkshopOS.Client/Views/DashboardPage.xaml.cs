using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WorkshopOS.Client.Services;
using WorkshopOS.Contracts.Operations;

namespace WorkshopOS.Client.Views;

public sealed partial class DashboardPage : Page
{
    public DashboardViewModel ViewModel { get; }

    public DashboardPage()
    {
        ViewModel = new DashboardViewModel(
            App.Services.GetRequiredService<ApiClient>(),
            App.Services.GetRequiredService<AuthSession>());
        InitializeComponent();
        DataContext = ViewModel;
        Loaded += async (_, _) => await ViewModel.RefreshCommand.ExecuteAsync(null);
    }

    private void Card_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not DashboardCardVm card || string.IsNullOrEmpty(card.Filter))
            return;
        var section = FindSection();
        if (section is not null)
            section.SelectTab("repairs", card.Filter);
        else
            Frame.Navigate(typeof(RepairsPage), card.Filter);
    }

    private void Urgent_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is UrgentJobDto job)
            Frame.Navigate(typeof(RepairDetailPage), job.Id);
    }

    private void MyTicket_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is MyTicketVm ticket)
            Frame.Navigate(typeof(RepairDetailPage), ticket.Id);
    }

    private void OpenCalendar_Click(object sender, RoutedEventArgs e)
    {
        var section = FindSection();
        if (section is not null)
            section.SelectTab("calendar");
        else
            Frame.Navigate(typeof(CalendarPage));
    }

    private void NewBooking_Click(object sender, RoutedEventArgs e)
    {
        var section = FindSection();
        if (section is not null)
            section.SelectTab("calendar", "new");
        else
            Frame.Navigate(typeof(CalendarPage), "new");
    }

    private SectionPage? FindSection()
    {
        DependencyObject? current = Frame;
        while (current is not null)
        {
            if (current is SectionPage section)
                return section;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: DashboardWidgetEditVm widget })
            ViewModel.MoveWidgetUpCommand.Execute(widget);
    }

    private void MoveDown_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: DashboardWidgetEditVm widget })
            ViewModel.MoveWidgetDownCommand.Execute(widget);
    }
}
