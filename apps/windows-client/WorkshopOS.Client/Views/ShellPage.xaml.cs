using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class ShellPage : Page
{
    public ShellViewModel ViewModel { get; }
    private readonly BarcodeWedge _wedge = new();

    public ShellPage()
    {
        ViewModel = App.Services.GetRequiredService<ShellViewModel>();
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += (_, _) => ViewModel.Stop();
        _wedge.Scanned += code =>
        {
            ViewModel.SearchQuery = code;
            OpenSearch();
        };
        _wedge.Attach(this);
        ViewModel.LiveToast += ShowLiveToast;
        ViewModel.OpenHref += HandleHref;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ContentFrame.Navigate(typeof(HomePage));
        _ = ViewModel.StartAsync();
    }

    public void OpenJob(string id) => ContentFrame.Navigate(typeof(JobDetailPage), id);

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.IsSettingsSelected)
        {
            ContentFrame.Navigate(typeof(SettingsPage));
            return;
        }
        NavigateTag((args.SelectedItem as NavigationViewItem)?.Tag as string);
    }

    private void NavigateTag(string? tag)
    {
        switch (tag)
        {
            case "home":
            case "dashboard":
                ContentFrame.Navigate(typeof(HomePage));
                break;
            case "new":
                ContentFrame.Navigate(typeof(NewJobPage));
                break;
            case "jobs":
            case "repairs":
                ContentFrame.Navigate(typeof(JobsPage));
                break;
            case "quotes":
                ContentFrame.Navigate(typeof(QuotesPage));
                break;
            case "queue":
                ContentFrame.Navigate(typeof(QueuePage));
                break;
            case "pickup":
                ContentFrame.Navigate(typeof(PickupPage));
                break;
            case "parts":
                ContentFrame.Navigate(typeof(PartsEtaPage));
                break;
            case "calendar":
            case "bookings":
                ContentFrame.Navigate(typeof(CalendarPage));
                break;
            case "customers":
                ContentFrame.Navigate(typeof(CustomersPage));
                break;
            case "bays":
                ContentFrame.Navigate(typeof(BayMapPage));
                break;
            case "tech":
                ContentFrame.Navigate(typeof(TechBoardPage));
                break;
            case "inventory":
            case "suppliers":
                ContentFrame.Navigate(typeof(InventoryPage));
                break;
            case "refurb":
                ContentFrame.Navigate(typeof(RefurbPage));
                break;
            case "pos":
                ContentFrame.Navigate(typeof(PosPage));
                break;
            case "board":
                ContentFrame.Navigate(typeof(BoardPage));
                break;
            case "print":
                ContentFrame.Navigate(typeof(PrintPage));
                break;
            case "owner":
                ContentFrame.Navigate(typeof(OwnerHubPage));
                break;
            case "shift":
                ContentFrame.Navigate(typeof(ShiftPage));
                break;
            case "employees":
                ContentFrame.Navigate(typeof(EmployeesPage));
                break;
            case "help":
                ContentFrame.Navigate(typeof(HelpPage));
                break;
        }
    }

    private void OpenReady_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(ViewModel.ReadyJobId))
            OpenJob(ViewModel.ReadyJobId!);
        else
            ContentFrame.Navigate(typeof(PickupPage));
    }

    private void OpenWalkIns_Click(object sender, RoutedEventArgs e) => ContentFrame.Navigate(typeof(QueuePage));

    private async void Lock_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var staff = await ViewModel.LoadLockStaffAsync();
            LockStaffBox.ItemsSource = staff;
            if (staff.Count > 0) LockStaffBox.SelectedIndex = 0;
        }
        catch { /* still show lock */ }
        LockPinBox.Password = "";
        LockError.Text = "";
        LockOverlay.Visibility = Visibility.Visible;
    }

    private void LockPin_Changed(object sender, RoutedEventArgs e) => LockError.Text = "";

    private async void Unlock_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var userId = LockStaffBox.SelectedValue as string;
            if (string.IsNullOrWhiteSpace(userId))
                throw new InvalidOperationException("Pick a staff member.");
            await ViewModel.UnlockWithPinAsync(userId, LockPinBox.Password);
            LockOverlay.Visibility = Visibility.Collapsed;
            LockPinBox.Password = "";
        }
        catch (Exception ex)
        {
            LockError.Text = ex.Message;
        }
    }

    private void Search_Click(object sender, RoutedEventArgs e) => OpenSearch();
    private void Search_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter) OpenSearch();
    }

    private async void OpenSearch()
    {
        var q = ViewModel.SearchQuery.Trim();
        if (string.IsNullOrWhiteSpace(q)) return;
        // Phone-like lookup goes to customers first.
        if (q.All(ch => char.IsDigit(ch) || ch is '+' or ' ' or '-') && q.Count(char.IsDigit) >= 8)
        {
            ContentFrame.Navigate(typeof(CustomersPage), q);
            return;
        }
        try
        {
            var jobs = await ViewModel.FindJobsAsync(q);
            if (jobs.Count == 1)
            {
                OpenJob(jobs[0].Id);
                return;
            }
        }
        catch { /* fall through */ }
        OpenJob(q);
    }

    private void Bell_Click(object sender, RoutedEventArgs e) => ViewModel.RefreshUnread();

    private void MarkAllRead_Click(object sender, RoutedEventArgs e) => ViewModel.MarkAllRead();

    private void Notification_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is AppNotificationItem item)
        {
            ViewModel.MarkRead(item);
            HandleHref(item.Href);
            BellFlyout.Hide();
        }
    }

    private void HandleHref(string? href)
    {
        if (string.IsNullOrWhiteSpace(href)) return;
        if (href.StartsWith("job:", StringComparison.OrdinalIgnoreCase))
            OpenJob(href[4..]);
        else if (href.StartsWith("walkin:", StringComparison.OrdinalIgnoreCase))
            ContentFrame.Navigate(typeof(QueuePage));
        else if (href.StartsWith("part:", StringComparison.OrdinalIgnoreCase))
            ContentFrame.Navigate(typeof(InventoryPage));
    }

    private void ShowLiveToast(AppNotificationItem item)
    {
        var card = new Border
        {
            Background = (Brush)Application.Current.Resources["WorkshopSurfaceBrush"],
            BorderBrush = (Brush)Application.Current.Resources["WorkshopAccentBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14),
            Opacity = 0,
            RenderTransform = new TranslateTransform { Y = -16 },
            Child = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new TextBlock { Text = item.Title, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap },
                    new TextBlock
                    {
                        Text = item.Body,
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = (Brush)Application.Current.Resources["WorkshopTextSecondaryBrush"],
                    },
                },
            },
        };

        ToastHost.Children.Insert(0, card);
        var fade = new DoubleAnimation { To = 1, Duration = TimeSpan.FromMilliseconds(220), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        var slide = new DoubleAnimation { To = 0, Duration = TimeSpan.FromMilliseconds(260), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        Storyboard.SetTarget(fade, card);
        Storyboard.SetTargetProperty(fade, "Opacity");
        Storyboard.SetTarget(slide, card.RenderTransform);
        Storyboard.SetTargetProperty(slide, "Y");
        var sb = new Storyboard();
        sb.Children.Add(fade);
        sb.Children.Add(slide);
        sb.Begin();

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.2) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            var outFade = new DoubleAnimation { To = 0, Duration = TimeSpan.FromMilliseconds(180) };
            var outSlide = new DoubleAnimation { To = -12, Duration = TimeSpan.FromMilliseconds(180) };
            Storyboard.SetTarget(outFade, card);
            Storyboard.SetTargetProperty(outFade, "Opacity");
            Storyboard.SetTarget(outSlide, card.RenderTransform);
            Storyboard.SetTargetProperty(outSlide, "Y");
            var outSb = new Storyboard();
            outSb.Children.Add(outFade);
            outSb.Children.Add(outSlide);
            outSb.Completed += (_, _) => ToastHost.Children.Remove(card);
            outSb.Begin();
        };
        timer.Start();
    }
}
