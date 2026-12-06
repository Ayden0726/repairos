using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using Windows.System;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class ShellPage : Page
{
    public ShellViewModel ViewModel { get; }
    private readonly BarcodeWedge _wedge = new();
    private readonly ApiClient _api;
    private readonly IKeyboardShortcutsService _shortcuts;
    private CancellationTokenSource? _paletteSearchCts;
    private readonly List<GlobalSearchHitDto> _paletteHits = new();

    public ShellPage()
    {
        ViewModel = App.Services.GetRequiredService<ShellViewModel>();
        _api = App.Services.GetRequiredService<ApiClient>();
        _shortcuts = App.Services.GetRequiredService<IKeyboardShortcutsService>();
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
        ViewModel.NavigationModulesChanged += ApplyModuleNavVisibility;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            ViewModel.SetBreadcrumbForTag("dashboard");
            ContentFrame.Navigate(typeof(HomePage));
            ApplyModuleNavVisibility();
            _ = StartShellAsync();
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "ShellPage.OnLoaded");
            CrashLog.ShowFatal(
                "Workshop OS stopped",
                "Workshop OS hit an error opening the main workspace.\n\n"
                + $"{ex.Message}\n\nDetails: {CrashLog.LogPath}",
                ex);
        }
    }

    private async Task StartShellAsync()
    {
        try
        {
            await ViewModel.StartAsync();
            ApplyModuleNavVisibility();
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "ShellPage.StartAsync");
            CrashLog.ShowFatal(
                "Workshop OS stopped",
                "Workshop OS hit an error starting the workspace.\n\n"
                + $"{ex.Message}\n\nDetails: {CrashLog.LogPath}",
                ex);
        }
    }

    private void ApplyModuleNavVisibility()
    {
        try
        {
            var modules = ViewModel.BusinessModules ?? new BusinessModulesDto();
            foreach (var item in NavView.MenuItems)
            {
                if (item is NavigationViewItem nvi)
                    ApplyNavItemVisibility(nvi, modules);
                else if (item is NavigationViewItemHeader header)
                    header.Visibility = Visibility.Visible;
            }
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "ShellPage.ApplyModuleNavVisibility");
        }
    }

    private void ApplyNavItemVisibility(NavigationViewItem item, BusinessModulesDto modules)
    {
        var tag = item.Tag as string;
        var role = ViewModel.UserRole;
        var visible = ModuleNav.IsTagVisible(tag, modules) && ShellNavigation.CanShowNavTag(role, tag);
        item.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (item.MenuItems?.Count > 0)
        {
            var anyChild = false;
            foreach (var child in item.MenuItems)
            {
                if (child is NavigationViewItem childItem)
                {
                    ApplyNavItemVisibility(childItem, modules);
                    if (childItem.Visibility == Visibility.Visible) anyChild = true;
                }
            }
            if (string.IsNullOrWhiteSpace(tag) && anyChild)
                item.Visibility = Visibility.Visible;
        }
    }

    public void RegisterOpenRecord(ShellOpenRecordKind kind, string id, string title) =>
        ViewModel.PushOpenRecord(kind, id, title);

    public void OpenJob(string id, string? title = null)
    {
        var label = string.IsNullOrWhiteSpace(title) ? $"Job {id}" : title.Trim();
        ViewModel.PushOpenRecord(ShellOpenRecordKind.Job, id, label);
        ViewModel.SetBreadcrumbForPage(typeof(JobDetailPage), id);
        ContentFrame.Navigate(typeof(JobDetailPage), id);
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.IsSettingsSelected)
        {
            ViewModel.SetBreadcrumbForTag("settings");
            ContentFrame.Navigate(typeof(SettingsPage));
            return;
        }
        NavigateTag((args.SelectedItem as NavigationViewItem)?.Tag as string);
    }

    private void NavigateTag(string? tag)
    {
        if (tag is not "quote-quick" and not "quote-new")
            ViewModel.SetBreadcrumbForTag(tag);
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
            case "quote-quick":
                ContentFrame.Navigate(typeof(QuotesPage), "quick");
                ViewModel.SetBreadcrumbForPage(typeof(QuotesPage), "quick");
                break;
            case "quote-new":
                ContentFrame.Navigate(typeof(QuotesPage), "new");
                ViewModel.SetBreadcrumbForPage(typeof(QuotesPage), "new");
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
                ContentFrame.Navigate(typeof(InventoryPage));
                break;
            case "suppliers":
                ContentFrame.Navigate(typeof(SuppliersPage));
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
            case "profile":
                ContentFrame.Navigate(typeof(ProfilePage));
                break;
        }
    }

    private void Profile_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.SetBreadcrumbForTag("profile");
        ContentFrame.Navigate(typeof(ProfilePage));
    }

    private void ContentFrame_Navigated(object sender, NavigationEventArgs e)
    {
        if (e.SourcePageType is null) return;
        if (e.SourcePageType == typeof(JobDetailPage) || e.SourcePageType == typeof(BenchJobSheetPage) || e.SourcePageType == typeof(SettingsPage)) return;
        ViewModel.SetBreadcrumbForPage(e.SourcePageType, e.Parameter);
    }

    private void QuickCreateFlyout_Opening(object sender, object e)
    {
        var role = ViewModel.UserRole;
        SetQuickCreateItemVisible(QuickCreateRepair, ShellNavigation.CanQuickCreate(role, "repair"));
        SetQuickCreateItemVisible(QuickCreateEstimate, ShellNavigation.CanQuickCreate(role, "quick-estimate"));
        SetQuickCreateItemVisible(QuickCreateQuote, ShellNavigation.CanQuickCreate(role, "quote"));
        SetQuickCreateItemVisible(QuickCreatePos, ShellNavigation.CanQuickCreate(role, "pos"));
        SetQuickCreateItemVisible(QuickCreateCustomer, ShellNavigation.CanQuickCreate(role, "customer"));
        SetQuickCreateItemVisible(QuickCreateBooking, ShellNavigation.CanQuickCreate(role, "booking"));
    }

    private static void SetQuickCreateItemVisible(MenuFlyoutItem item, bool show) =>
        item.Visibility = show ? Visibility.Visible : Visibility.Collapsed;

    private void QuickCreate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: string action }) return;
        QuickCreateFlyout.Hide();
        switch (action)
        {
            case "repair":
                NavigateTag("new");
                SelectNavTag("new");
                break;
            case "quick-estimate":
                ViewModel.SetBreadcrumbForPage(typeof(QuotesPage), "quick");
                ContentFrame.Navigate(typeof(QuotesPage), "quick");
                SelectNavTag("quotes");
                break;
            case "quote":
                ViewModel.SetBreadcrumbForPage(typeof(QuotesPage), "new");
                ContentFrame.Navigate(typeof(QuotesPage), "new");
                SelectNavTag("quotes");
                break;
            case "pos":
                NavigateTag("pos");
                SelectNavTag("pos");
                break;
            case "customer":
                ViewModel.SetBreadcrumbForTag("customers");
                ContentFrame.Navigate(typeof(CustomersPage));
                SelectNavTag("customers");
                break;
            case "booking":
                ViewModel.SetBreadcrumbForTag("bookings");
                ContentFrame.Navigate(typeof(CalendarPage));
                SelectNavTag("bookings");
                break;
        }
    }

    private void PinNav_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.TogglePinCurrentNav();
        ToolTipService.SetToolTip(PinNavButton,
            ViewModel.IsCurrentNavPinned ? "Remove from favourites" : "Pin this page to favourites");
    }

    private void PinnedNav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag })
            NavigateTag(tag);
    }

    private void OpenTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ShellOpenRecordItem tab }) return;
        switch (tab.Kind)
        {
            case ShellOpenRecordKind.Job:
            case ShellOpenRecordKind.Quote:
                OpenJob(tab.Id, tab.Title);
                break;
            case ShellOpenRecordKind.Customer:
                ViewModel.SetBreadcrumbForPage(typeof(CustomersPage), tab.Title);
                ContentFrame.Navigate(typeof(CustomersPage), tab.Title);
                SelectNavTag("customers");
                break;
        }
    }

    private void CloseTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ShellOpenRecordItem tab })
            ViewModel.RemoveOpenRecord(tab);
    }

    private void SelectNavTag(string tag)
    {
        foreach (var item in NavView.MenuItems)
        {
            if (TrySelectNavItem(item, tag)) return;
        }
    }

    private bool TrySelectNavItem(object item, string tag)
    {
        if (item is NavigationViewItem { Tag: string t } && string.Equals(t, tag, StringComparison.OrdinalIgnoreCase))
        {
            NavView.SelectedItem = item;
            return true;
        }
        if (item is NavigationViewItem { MenuItems: { } children })
        {
            foreach (var child in children)
            {
                if (TrySelectNavItem(child, tag)) return true;
            }
        }
        return false;
    }

    public async void ShowLockOverlay() => await ShowLockOverlayAsync();

    private async Task ShowLockOverlayAsync()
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

    private void OpenReady_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(ViewModel.ReadyJobId))
            OpenJob(ViewModel.ReadyJobId!);
        else
            ContentFrame.Navigate(typeof(PickupPage));
    }

    private void OpenWalkIns_Click(object sender, RoutedEventArgs e) => ContentFrame.Navigate(typeof(QueuePage));

    private async void Lock_Click(object sender, RoutedEventArgs e) => await ShowLockOverlayAsync();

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
        if (e.Key == VirtualKey.Enter) OpenSearch();
    }

    private void Shell_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape && CommandPaletteOverlay.Visibility == Visibility.Visible)
        {
            CloseCommandPalette();
            e.Handled = true;
            return;
        }

        if (_shortcuts.TryGetActionForKey(e.Key, out var action))
        {
            RunShortcut(action);
            e.Handled = true;
        }
    }

    private void RunShortcut(ShortcutAction action)
    {
        switch (action)
        {
            case ShortcutAction.Help:
                NavigateTag("help");
                break;
            case ShortcutAction.QuickEstimate:
                ContentFrame.Navigate(typeof(QuotesPage), "quick");
                break;
            case ShortcutAction.NewRepair:
                NavigateTag("new");
                break;
            case ShortcutAction.PointOfSale:
            case ShortcutAction.Checkout:
                NavigateTag("pos");
                break;
            case ShortcutAction.InventoryLookup:
                NavigateTag("inventory");
                break;
            case ShortcutAction.PickupDesk:
                NavigateTag("pickup");
                break;
            case ShortcutAction.LockWorkstation:
                ShowLockOverlay();
                break;
        }
    }

    private void CommandPalette_Accelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        OpenCommandPalette();
    }

    private void OpenCommandPalette()
    {
        CommandPaletteOverlay.Visibility = Visibility.Visible;
        CommandPaletteBox.Text = ViewModel.SearchQuery ?? "";
        CommandPaletteBox.Focus(FocusState.Programmatic);
        CommandPaletteBox.SelectAll();
        _ = RunPaletteSearchAsync(CommandPaletteBox.Text);
    }

    private void CloseCommandPalette()
    {
        _paletteSearchCts?.Cancel();
        CommandPaletteOverlay.Visibility = Visibility.Collapsed;
        CommandPaletteList.ItemsSource = null;
        _paletteHits.Clear();
    }

    private void CommandPalette_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            CloseCommandPalette();
            e.Handled = true;
        }
    }

    private void CommandPaletteBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            CloseCommandPalette();
            e.Handled = true;
            return;
        }
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            if (CommandPaletteList.SelectedItem is GlobalSearchHitDto selected)
                OpenPaletteHit(selected);
            else if (_paletteHits.Count > 0)
                OpenPaletteHit(_paletteHits[0]);
            return;
        }
        if (e.Key == VirtualKey.Down && CommandPaletteList.Items.Count > 0)
        {
            CommandPaletteList.SelectedIndex = Math.Min(
                CommandPaletteList.SelectedIndex < 0 ? 0 : CommandPaletteList.SelectedIndex + 1,
                CommandPaletteList.Items.Count - 1);
            CommandPaletteList.ScrollIntoView(CommandPaletteList.SelectedItem);
            e.Handled = true;
        }
        if (e.Key == VirtualKey.Up && CommandPaletteList.Items.Count > 0)
        {
            CommandPaletteList.SelectedIndex = Math.Max(0, CommandPaletteList.SelectedIndex - 1);
            CommandPaletteList.ScrollIntoView(CommandPaletteList.SelectedItem);
            e.Handled = true;
        }
    }

    private void CommandPaletteBox_TextChanged(object sender, TextChangedEventArgs e) =>
        _ = RunPaletteSearchAsync(CommandPaletteBox.Text);

    private async Task RunPaletteSearchAsync(string? raw)
    {
        _paletteSearchCts?.Cancel();
        var cts = new CancellationTokenSource();
        _paletteSearchCts = cts;
        var q = (raw ?? "").Trim();
        if (q.Length < 1)
        {
            _paletteHits.Clear();
            CommandPaletteList.ItemsSource = null;
            CommandPaletteHint.Text = "Type to search · Esc closes · Ctrl+K";
            return;
        }
        try
        {
            await Task.Delay(120, cts.Token);
            var result = await _api.SearchAsync(q);
            if (cts.IsCancellationRequested) return;
            _paletteHits.Clear();
            _paletteHits.AddRange(result.Customers);
            _paletteHits.AddRange(result.Jobs);
            _paletteHits.AddRange(result.Quotes);
            _paletteHits.AddRange(result.Parts);
            CommandPaletteList.ItemsSource = _paletteHits.ToList();
            CommandPaletteList.SelectedIndex = _paletteHits.Count > 0 ? 0 : -1;
            CommandPaletteHint.Text = _paletteHits.Count == 0
                ? "No matches · Esc closes"
                : $"{_paletteHits.Count} result(s) · Enter opens · Esc closes";
        }
        catch (TaskCanceledException) { /* superseded */ }
        catch (Exception ex)
        {
            if (cts.IsCancellationRequested) return;
            CommandPaletteHint.Text = ex.Message;
        }
    }

    private void CommandPalette_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is GlobalSearchHitDto hit)
            OpenPaletteHit(hit);
    }

    private void OpenPaletteHit(GlobalSearchHitDto hit)
    {
        CloseCommandPalette();
        var href = hit.Href ?? "";
        if (href.StartsWith("job:", StringComparison.OrdinalIgnoreCase))
        {
            OpenJob(href[4..], hit.DisplayLine);
            return;
        }
        if (href.StartsWith("customer:", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(hit.Kind, "customer", StringComparison.OrdinalIgnoreCase))
        {
            var title = string.IsNullOrWhiteSpace(hit.Title) ? hit.Id : hit.Title;
            ViewModel.PushOpenRecord(ShellOpenRecordKind.Customer, hit.Id, title);
            ViewModel.SetBreadcrumbForPage(typeof(CustomersPage), title);
            ContentFrame.Navigate(typeof(CustomersPage), title);
            return;
        }
        if (href.StartsWith("part:", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(hit.Kind, "part", StringComparison.OrdinalIgnoreCase))
        {
            ContentFrame.Navigate(typeof(InventoryPage), hit.Title);
            return;
        }
        if (string.Equals(hit.Kind, "quote", StringComparison.OrdinalIgnoreCase) &&
            href.StartsWith("job:", StringComparison.OrdinalIgnoreCase))
        {
            OpenJob(href[4..], hit.DisplayLine);
            return;
        }
        HandleHref(href);
    }

    private async void OpenSearch()
    {
        var q = ViewModel.SearchQuery.Trim();
        if (string.IsNullOrWhiteSpace(q))
        {
            OpenCommandPalette();
            return;
        }
        // Phone-like lookup goes to customers first.
        if (q.All(ch => char.IsDigit(ch) || ch is '+' or ' ' or '-') && q.Count(char.IsDigit) >= 8)
        {
            ContentFrame.Navigate(typeof(CustomersPage), q);
            return;
        }
        try
        {
            var result = await _api.SearchAsync(q);
            var jobs = result.Jobs;
            if (jobs.Count == 1)
            {
                OpenJob(jobs[0].Id);
                return;
            }
            if (jobs.Count == 0 && result.Customers.Count == 1)
            {
                ContentFrame.Navigate(typeof(CustomersPage), result.Customers[0].Title);
                return;
            }
            OpenCommandPalette();
            return;
        }
        catch { /* fall through */ }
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

    private async void MarkAllRead_Click(object sender, RoutedEventArgs e) => await ViewModel.MarkAllReadAsync();

    private async void Notification_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not AppNotificationItem item) return;
        await ViewModel.MarkReadAsync(item);
        if (NotificationAccess.CanOpenHref(ViewModel.UserRole, item.Href))
            HandleHref(item.Href);
        BellFlyout.Hide();
    }

    private void HandleHref(string? href)
    {
        if (string.IsNullOrWhiteSpace(href)) return;
        if (!NotificationAccess.CanOpenHref(ViewModel.UserRole, href)) return;
        if (href.StartsWith("job:", StringComparison.OrdinalIgnoreCase))
            OpenJob(href[4..]);
        else if (href.StartsWith("customer:", StringComparison.OrdinalIgnoreCase))
            ContentFrame.Navigate(typeof(CustomersPage), href[9..]);
        else if (href.StartsWith("walkin:", StringComparison.OrdinalIgnoreCase))
            ContentFrame.Navigate(typeof(QueuePage));
        else if (href.StartsWith("part:", StringComparison.OrdinalIgnoreCase))
            ContentFrame.Navigate(typeof(InventoryPage), href[5..]);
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
        var ui = App.Services.GetRequiredService<IUiPreferencesService>();
        if (!ui.AnimationsEnabled)
        {
            card.Opacity = 1;
            ((TranslateTransform)card.RenderTransform).Y = 0;
            var instant = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.2) };
            instant.Tick += (_, _) =>
            {
                instant.Stop();
                ToastHost.Children.Remove(card);
            };
            instant.Start();
            return;
        }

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

    internal static ShellPage? FindInTree(DependencyObject start)
    {
        DependencyObject? current = start;
        while (current is not null)
        {
            if (current is ShellPage shell) return shell;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }
}
