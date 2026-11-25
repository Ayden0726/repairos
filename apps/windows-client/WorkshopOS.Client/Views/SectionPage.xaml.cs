using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace WorkshopOS.Client.Views;

public sealed record SectionNavArgs(string Section, string Tab, bool HomeMode, object? Parameter = null);

public sealed partial class SectionPage : Page
{
    private bool _suppress;
    private string _section = "jobs";
    private bool _home;
    private string? _pendingKey;
    private object? _pendingParameter;

    public string SectionKey => _section;

    public SectionPage()
    {
        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        var args = e.Parameter as SectionNavArgs ?? new SectionNavArgs("jobs", "dashboard", false);
        _section = args.Section;
        _home = args.HomeMode;
        _pendingKey = args.Tab;
        _pendingParameter = args.Parameter;
        BuildTabs(args.Tab);
    }

    public void SelectTab(string key, object? parameter = null)
    {
        _pendingKey = key;
        _pendingParameter = parameter;
        var item = Tabs.Items.OfType<PivotItem>().FirstOrDefault(p => p.Tag as string == key);
        if (item is null)
            item = Tabs.Items.OfType<PivotItem>().FirstOrDefault();
        if (item is null) return;

        if (ReferenceEquals(Tabs.SelectedItem, item))
            Show(item.Tag as string ?? key);
        else
            Tabs.SelectedItem = item;
    }

    private void BuildTabs(string selectedKey)
    {
        _suppress = true;
        Tabs.Items.Clear();
        foreach (var tab in TabsFor(_section, _home))
        {
            Tabs.Items.Add(new PivotItem
            {
                Header = tab.Header,
                Tag = tab.Key
            });
        }
        _suppress = false;

        var match = Tabs.Items.OfType<PivotItem>().FirstOrDefault(p => p.Tag as string == selectedKey)
            ?? Tabs.Items.OfType<PivotItem>().FirstOrDefault();
        if (match is null) return;
        if (ReferenceEquals(Tabs.SelectedItem, match))
            Show(match.Tag as string ?? selectedKey);
        else
            Tabs.SelectedItem = match;
    }

    private void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (Tabs.SelectedItem is PivotItem item && item.Tag is string key)
            Show(key);
    }

    private void Show(string key)
    {
        var tab = TabsFor(_section, _home).FirstOrDefault(t => t.Key == key);
        if (tab.Page is null) return;
        var parameter = tab.Parameter;
        if (_pendingKey == key)
        {
            parameter = _pendingParameter ?? tab.Parameter;
            _pendingKey = null;
            _pendingParameter = null;
        }
        Host.Navigate(tab.Page, parameter);
    }

    private static IEnumerable<(string Key, string Header, Type Page, object? Parameter)> TabsFor(string section, bool home)
    {
        switch (section)
        {
            case "stock":
                yield return ("inventory", home ? "Parts" : "Parts", typeof(InventoryPage), null);
                if (!home)
                {
                    yield return ("purchasing", "Orders", typeof(PurchaseOrdersPage), null);
                    yield return ("used", "Phones", typeof(UsedTechPage), null);
                    yield return ("donors", "Donors", typeof(DonorsPage), null);
                    yield return ("fitment", "Fitment", typeof(FitmentPage), null);
                }
                yield break;
            case "pos":
                yield return ("pos", "Register", typeof(PosPage), null);
                yield return ("invoices", "Invoices", typeof(GenericListPage), new GenericListArgs("Invoices", "api/invoices"));
                if (!home)
                    yield return ("refunds", "Refunds", typeof(RefundsPage), null);
                yield break;
            case "owner":
                yield return ("reports", home ? "Money" : "Reports", typeof(ReportsPage), null);
                if (!home)
                {
                    yield return ("expenses", "Expenses", typeof(ExpensesPage), null);
                    yield return ("website_inbox", "Website", typeof(WebsiteInboxPage), null);
                }
                yield break;
            default:
                yield return ("dashboard", "Today", typeof(DashboardPage), null);
                yield return ("repairs", "Jobs", typeof(RepairsPage), null);
                yield return ("calendar", "Bookings", typeof(CalendarPage), null);
                yield return ("quotes", "Quotes", typeof(QuotesPage), null);
                if (!home)
                    yield return ("warranty_claims", "Warranty", typeof(WarrantyClaimsPage), null);
                yield break;
        }
    }
}
