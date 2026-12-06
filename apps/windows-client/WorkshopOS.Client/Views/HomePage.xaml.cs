using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class HomePage : Page
{
    public HomeViewModel ViewModel { get; }
    private readonly AuthSession _session;

    public HomePage()
    {
        ViewModel = App.Services.GetRequiredService<HomeViewModel>();
        _session = App.Services.GetRequiredService<AuthSession>();
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel.LoadCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "HomePage.Load");
            ViewModel.Error = ex.Message;
        }
    }

    private void NewTicket_Click(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(NewJobPage));
    private void NewQuote_Click(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(QuotesPage), "new");
    private void Pickup_Click(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(PickupPage));
    private void Refurb_Click(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(RefurbPage));
    private void WalkIn_Click(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(QueuePage));
    private void Calendar_Click(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(CalendarPage));
    private void Inventory_Click(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(InventoryPage));
    private void TechBoard_Click(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(TechBoardPage));
    private void PartsEta_Click(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(PartsEtaPage));
    private void Reports_Click(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(OwnerHubPage));
    private void Pos_Click(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(PosPage));

    private async void CalendarDay_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string day })
            await ViewModel.SelectCalendarDayAsync(day);
    }

    private void Job_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is HomeJobDto job)
            JobNavigation.OpenJob(Frame, _session.User?.Role, job.Id);
    }

    private void Reminder_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not HomeReminderDto rem || string.IsNullOrWhiteSpace(rem.Href)) return;
        if (rem.Href.StartsWith("job:", StringComparison.OrdinalIgnoreCase))
            Frame?.Navigate(typeof(JobDetailPage), rem.Href[4..]);
        else if (rem.Href.StartsWith("part:", StringComparison.OrdinalIgnoreCase))
            Frame?.Navigate(typeof(InventoryPage));
    }

    private void LowStock_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is InventoryPartDto)
            Frame?.Navigate(typeof(InventoryPage));
    }

    private void PartsEtaJob_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is PartsEtaJobDto job && !string.IsNullOrWhiteSpace(job.Id))
            Frame?.Navigate(typeof(JobDetailPage), job.Id);
        else
            Frame?.Navigate(typeof(PartsEtaPage));
    }

    private void HomeNotification_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not NotificationDto note || string.IsNullOrWhiteSpace(note.Href)) return;
        if (!NotificationAccess.CanOpenHref(ViewModel.UserRole, note.Href)) return;
        if (note.Href.StartsWith("job:", StringComparison.OrdinalIgnoreCase))
            Frame?.Navigate(typeof(JobDetailPage), note.Href[4..]);
        else if (note.Href.StartsWith("part:", StringComparison.OrdinalIgnoreCase))
            Frame?.Navigate(typeof(InventoryPage), note.Href[5..]);
        else if (note.Href.StartsWith("walkin:", StringComparison.OrdinalIgnoreCase))
            Frame?.Navigate(typeof(QueuePage));
    }

    private async void CheckIn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
        {
            await ViewModel.CheckInAppointmentAsync(id);
            if (!string.IsNullOrWhiteSpace(ViewModel.LastConvertedJobId))
                Frame?.Navigate(typeof(JobDetailPage), ViewModel.LastConvertedJobId);
        }
    }

    private async void AckHandoff_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
            await ViewModel.AckHandoffAsync(id);
    }

    private async void Approve_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
            await ViewModel.DecideApprovalAsync(id, "approved");
    }

    private async void Deny_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
            await ViewModel.DecideApprovalAsync(id, "denied");
    }

    private void WidgetUp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: HomeWidgetPrefRow row })
            ViewModel.MoveWidgetUpCommand.Execute(row);
    }

    private void WidgetDown_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: HomeWidgetPrefRow row })
            ViewModel.MoveWidgetDownCommand.Execute(row);
    }

    private void WidgetHide_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: HomeWidgetPrefRow row } && row.Permitted && !row.Hidden)
            ViewModel.ToggleWidgetHiddenCommand.Execute(row);
    }

    private void WidgetShow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: HomeWidgetPrefRow row } && row.Permitted && row.Hidden)
            ViewModel.ToggleWidgetHiddenCommand.Execute(row);
    }
}
