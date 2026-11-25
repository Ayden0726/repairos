using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.ViewModels;
using WorkshopOS.Contracts.Common;
using WorkshopOS.Contracts.Operations;

namespace WorkshopOS.Client.Views;

public sealed partial class ShellPage : Page
{
    public ShellViewModel ViewModel { get; }

    public ShellPage()
    {
        ViewModel = App.Services.GetRequiredService<ShellViewModel>();
        InitializeComponent();
        DataContext = ViewModel;
        ViewModel.OpenModule = NavigateToModule;
        ViewModel.OpenSearchRoute = NavigateSearchRoute;
        ViewModel.LoggedOut = () => Frame.Navigate(typeof(LoginPage));
        Unloaded += (_, _) => ViewModel.StopNotificationPolling();
        Loaded += async (_, _) =>
        {
            await ViewModel.LoadCommand.ExecuteAsync(null);
            BuildNavigation();
            OpenSection("jobs", "dashboard");
        };
    }

    private void CommandCentreAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        SearchBox.Focus(FocusState.Programmatic);
        ViewModel.OpenCommandCentreCommand.Execute(null);
    }

    private void BuildNavigation()
    {
        NavView.MenuItems.Clear();
        AddNav("Jobs", "jobs", Symbol.Repair);
        if (ViewModel.IsOffline || ViewModel.CanSeeModule("customers"))
            AddNav("Customers", "customers", Symbol.People);
        if (ViewModel.IsOffline || ViewModel.CanSeeModule("inventory"))
            AddNav("Inventory", "stock", Symbol.Library);
        if (!ViewModel.IsHomeMode && (ViewModel.IsOffline || ViewModel.CanSeeModule("pos") || ViewModel.CanSeeModule("invoices")))
            AddNav("POS", "pos", Symbol.Shop);
        if (ViewModel.IsOffline || ViewModel.CanSeeModule("reports") || ViewModel.CanSeeModule("expenses"))
            AddNav(ViewModel.IsHomeMode ? "Money" : "Owner", "owner", Symbol.View);
    }

    private void AddNav(string title, string tag, Symbol icon) =>
        NavView.MenuItems.Add(new NavigationViewItem
        {
            Content = title,
            Tag = tag,
            Icon = new SymbolIcon(icon)
        });

    private void OpenSection(string section, string tab, object? parameter = null)
    {
        ViewModel.CurrentPageTitle = section switch
        {
            "customers" => "Customers",
            "stock" => ViewModel.IsHomeMode ? "Parts" : "Inventory",
            "pos" => "POS",
            "owner" => ViewModel.IsHomeMode ? "Money" : "Owner",
            _ => "Jobs"
        };

        if (ContentFrame.Content is SectionPage page && page.SectionKey == section)
        {
            page.SelectTab(tab, parameter);
            SelectNavKey(section);
            return;
        }

        ContentFrame.Navigate(typeof(SectionPage), new SectionNavArgs(section, tab, ViewModel.IsHomeMode, parameter));
        SelectNavKey(section);
    }

    private void NavigateToModule(string key, int phase, bool implemented)
    {
        if (key is "settings" or "users" or "backups")
        {
            if (!ViewModel.CanOpenSettings)
            {
                ContentFrame.Navigate(typeof(PlaceholderPage),
                    new PlaceholderArgs(key, phase, "Your role cannot open Settings."));
                return;
            }
        }
        else if (!ViewModel.CanSeeModule(key) && key is not ("repairs_waiting_approval" or "repairs_waiting_parts" or "repairs_ready"))
        {
            ContentFrame.Navigate(typeof(PlaceholderPage),
                new PlaceholderArgs(key, phase, "Your role cannot open this module."));
            return;
        }
        else if (key.StartsWith("repairs_", StringComparison.OrdinalIgnoreCase) && !ViewModel.CanSeeModule("repairs"))
        {
            ContentFrame.Navigate(typeof(PlaceholderPage),
                new PlaceholderArgs(key, phase, "Your role cannot open Repairs."));
            return;
        }

        if (!implemented)
        {
            ContentFrame.Navigate(typeof(PlaceholderPage), new PlaceholderArgs(key, phase));
            return;
        }

        switch (key)
        {
            case "dashboard":
                OpenSection("jobs", "dashboard");
                return;
            case "settings":
                ContentFrame.Navigate(typeof(SettingsPage));
                return;
            case "users":
                ContentFrame.Navigate(typeof(SettingsPage), "users");
                return;
            case "backups":
                ContentFrame.Navigate(typeof(SettingsPage), "backups");
                return;
            case "customers":
                ViewModel.CurrentPageTitle = "Customers";
                ContentFrame.Navigate(typeof(CustomersPage));
                SelectNavKey("customers");
                return;
            case "repairs":
                OpenSection("jobs", "repairs");
                return;
            case "repairs_waiting_approval":
                OpenSection("jobs", "repairs", "awaiting_approval");
                return;
            case "repairs_waiting_parts":
                OpenSection("jobs", "repairs", "waiting_parts");
                return;
            case "repairs_ready":
                OpenSection("jobs", "repairs", "ready_pickup");
                return;
            case "inventory":
                OpenSection("stock", "inventory");
                return;
            case "reports":
                OpenSection("owner", "reports");
                return;
            case "quotes":
                OpenSection("jobs", "quotes");
                return;
            case "invoices":
                OpenSection("pos", "invoices");
                return;
            case "expenses":
                OpenSection("owner", "expenses");
                return;
            case "pos":
                OpenSection("pos", "pos");
                return;
            case "purchasing":
                OpenSection("stock", "purchasing");
                return;
            case "calendar":
                OpenSection("jobs", "calendar");
                return;
            case "used":
                OpenSection("stock", "used");
                return;
            case "donors":
                OpenSection("stock", "donors");
                return;
            case "loans":
                OpenSection("jobs", "dashboard");
                return;
            case "warranty_claims":
                OpenSection("jobs", "warranty_claims");
                return;
            case "refunds":
                OpenSection("pos", "refunds");
                return;
            case "website_inbox":
                OpenSection("owner", "website_inbox");
                return;
            case "fitment":
                OpenSection("stock", "fitment");
                return;
            case "notifications":
                ContentFrame.Navigate(typeof(GenericListPage), new GenericListArgs("Notifications", "api/notifications"));
                return;
            case "ai":
                ContentFrame.Navigate(typeof(AiAssistPage));
                return;
            case "knowledge":
                ContentFrame.Navigate(typeof(GenericListPage), new GenericListArgs("Knowledge Base", "api/knowledge"));
                return;
        }

        ContentFrame.Navigate(typeof(PlaceholderPage), new PlaceholderArgs(key, phase));
    }

    private void NavigateSearchRoute(string route)
    {
        if (string.IsNullOrWhiteSpace(route)) return;
        var path = route.Trim();

        if (path.StartsWith("/repairs/new", StringComparison.OrdinalIgnoreCase))
        {
            ViewModel.CurrentPageTitle = "New repair";
            ContentFrame.Navigate(typeof(NewRepairPage));
            SelectNavKey("jobs");
            return;
        }
        if (path.StartsWith("/repairs/", StringComparison.OrdinalIgnoreCase) &&
            Guid.TryParse(path["/repairs/".Length..].Trim('/'), out var repairId))
        {
            ContentFrame.Navigate(typeof(RepairDetailPage), repairId);
            SelectNavKey("jobs");
            return;
        }
        if (path.StartsWith("/customers/new", StringComparison.OrdinalIgnoreCase))
        {
            ContentFrame.Navigate(typeof(CustomersPage));
            SelectNavKey("customers");
            return;
        }
        if (path.StartsWith("/customers/", StringComparison.OrdinalIgnoreCase) &&
            Guid.TryParse(path["/customers/".Length..].Trim('/'), out var customerId))
        {
            ContentFrame.Navigate(typeof(CustomerDetailPage), customerId);
            SelectNavKey("customers");
            return;
        }
        if (path.StartsWith("/quotes", StringComparison.OrdinalIgnoreCase))
        {
            OpenSection("jobs", "quotes");
            return;
        }
        if (path.StartsWith("/invoices", StringComparison.OrdinalIgnoreCase))
        {
            OpenSection("pos", "invoices");
            return;
        }
        if (path.StartsWith("/expenses", StringComparison.OrdinalIgnoreCase))
        {
            OpenSection("owner", "expenses");
            return;
        }
        if (path.StartsWith("/pos", StringComparison.OrdinalIgnoreCase))
        {
            OpenSection("pos", "pos");
            return;
        }
        if (path.StartsWith("/inventory", StringComparison.OrdinalIgnoreCase))
        {
            OpenSection("stock", "inventory");
            return;
        }
        if (path.StartsWith("/calendar", StringComparison.OrdinalIgnoreCase))
        {
            OpenSection("jobs", "calendar");
            return;
        }
        if (path.StartsWith("/used", StringComparison.OrdinalIgnoreCase))
        {
            OpenSection("stock", "used");
            return;
        }
        if (path.StartsWith("/purchasing", StringComparison.OrdinalIgnoreCase))
        {
            OpenSection("stock", "purchasing");
            return;
        }
        if (path.StartsWith("/settings", StringComparison.OrdinalIgnoreCase))
        {
            ContentFrame.Navigate(typeof(SettingsPage), path.Contains("users", StringComparison.OrdinalIgnoreCase) ? "users" : null);
            return;
        }

        ViewModel.NavigateByKey("dashboard");
    }

    private void NavView_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.IsSettingsInvoked)
        {
            ViewModel.CurrentPageTitle = "Settings";
            ContentFrame.Navigate(typeof(SettingsPage));
            return;
        }

        if (args.InvokedItemContainer is NavigationViewItem item && item.Tag is string key)
        {
            switch (key)
            {
                case "jobs":
                    OpenSection("jobs", "dashboard");
                    return;
                case "stock":
                    OpenSection("stock", "inventory");
                    return;
                case "pos":
                    OpenSection("pos", "pos");
                    return;
                case "owner":
                    OpenSection("owner", "reports");
                    return;
                case "customers":
                    ViewModel.NavigateByKey("customers");
                    return;
                default:
                    ViewModel.NavigateByKey(key);
                    return;
            }
        }
    }

    private void SelectNavKey(string key)
    {
        foreach (var obj in NavView.MenuItems)
        {
            if (obj is NavigationViewItem item)
            {
                if (item.Tag as string == key)
                {
                    NavView.SelectedItem = item;
                    return;
                }
                foreach (var child in item.MenuItems.OfType<NavigationViewItem>())
                {
                    if (child.Tag as string == key)
                    {
                        NavView.SelectedItem = child;
                        return;
                    }
                }
            }
        }
    }

    private void OnSearchKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            if (ViewModel.SelectedSearchHit is not null)
                ViewModel.ActivateSearchHitCommand.Execute(ViewModel.SelectedSearchHit);
            else if (ViewModel.SearchHits.Count > 0)
                ViewModel.ActivateSearchHitCommand.Execute(ViewModel.SearchHits[0]);
            else
                ViewModel.SearchCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Escape)
        {
            ViewModel.CloseCommandCentreCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Down && ViewModel.SearchHits.Count > 0)
        {
            var idx = ViewModel.SelectedSearchHit is null ? -1 : ViewModel.SearchHits.IndexOf(ViewModel.SelectedSearchHit);
            idx = Math.Min(ViewModel.SearchHits.Count - 1, idx + 1);
            ViewModel.SelectedSearchHit = ViewModel.SearchHits[idx];
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Up && ViewModel.SearchHits.Count > 0)
        {
            var idx = ViewModel.SelectedSearchHit is null ? 0 : ViewModel.SearchHits.IndexOf(ViewModel.SelectedSearchHit);
            idx = Math.Max(0, idx - 1);
            ViewModel.SelectedSearchHit = ViewModel.SearchHits[idx];
            e.Handled = true;
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (ViewModel.IsCommandCentreOpen)
            ViewModel.SearchCommand.Execute(null);
    }

    private void SearchHit_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is SearchHitRow hit)
            ViewModel.ActivateSearchHitCommand.Execute(hit);
    }

    private void CommandCentreBackdrop_Tapped(object sender, TappedRoutedEventArgs e)
    {
        ViewModel.CloseCommandCentreCommand.Execute(null);
    }

    private void CommandCentrePanel_Tapped(object sender, TappedRoutedEventArgs e) => e.Handled = true;

    private async void Notifications_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.RefreshNotificationsAsync(showBannerForNew: false);
    }

    private void OpenAllNotifications_Click(object sender, RoutedEventArgs e)
    {
        NotificationsFlyout.Hide();
        ViewModel.CurrentPageTitle = "Notifications";
        ContentFrame.Navigate(typeof(GenericListPage), new GenericListArgs("Notifications", "api/notifications"));
    }

    private async void NotificationItem_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not NotificationDto note) return;
        NotificationsFlyout.Hide();
        if (!note.IsRead)
            await ViewModel.MarkNotificationReadAsync(note.Id);
        ViewModel.CurrentPageTitle = "Notifications";
        ContentFrame.Navigate(typeof(GenericListPage), new GenericListArgs("Notifications", "api/notifications"));
    }

    private void NewTicket_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.CurrentPageTitle = "New repair";
        ContentFrame.Navigate(typeof(NewRepairPage));
        SelectNavKey("repairs");
    }
}
