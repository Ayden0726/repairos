using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.Views;
using Visibility = Microsoft.UI.Xaml.Visibility;

namespace WorkshopOS.Client.ViewModels;

public partial class ServerConnectViewModel : ObservableObject
{
    private readonly IAppSettingsStore _settings;
    private readonly ApiClient _api;

    public ServerConnectViewModel(IAppSettingsStore settings, ApiClient api)
    {
        _settings = settings;
        _api = api;
        ServerUrl = settings.ServerUrl ?? ClientBrand.DefaultServerUrl;
        HasSavedServer = settings.HasServerUrl;
        SavedServerLabel = settings.HasServerUrl
            ? $"{settings.LastShopName ?? "Workshop server"} · {settings.ServerUrl}"
            : "";
        foreach (var url in settings.RecentServers) RecentServers.Add(url);
        HasRecentServers = RecentServers.Count > 0;
    }

    public ObservableCollection<string> FoundServers { get; } = new();
    public ObservableCollection<string> RecentServers { get; } = new();

    [ObservableProperty] private string serverUrl = "";
    [ObservableProperty] private string? error;
    [ObservableProperty] private string? statusText;
    [ObservableProperty] private bool busy;
    [ObservableProperty] private bool hasSavedServer;
    [ObservableProperty] private string savedServerLabel = "";
    [ObservableProperty] private bool showAdvanced;
    [ObservableProperty] private bool hasFoundServers;
    [ObservableProperty] private bool hasRecentServers;
    [ObservableProperty] private string primaryActionLabel = "Continue";

    public Visibility SavedServerVisibility => HasSavedServer ? Visibility.Visible : Visibility.Collapsed;
    public Visibility FoundServersVisibility => HasFoundServers ? Visibility.Visible : Visibility.Collapsed;
    public Visibility RecentServersVisibility => HasRecentServers ? Visibility.Visible : Visibility.Collapsed;
    public Visibility AdvancedVisibility => ShowAdvanced ? Visibility.Visible : Visibility.Collapsed;

    public async Task BootstrapAsync()
    {
        StatusText = "Checking for your workshop…";
        Error = null;

        if (_settings.HasServerUrl)
        {
            Busy = true;
            try
            {
                var saved = ServerDiscovery.NormalizeUrl(_settings.ServerUrl);
                var probe = await ServerDiscovery.ProbeAsync(saved, TimeSpan.FromSeconds(1.5));
                if (probe is not null)
                {
                    StatusText = $"Reconnecting to {probe.ShopName}…";
                    await ConnectToUrlAsync(probe.Url, quiet: true);
                    return;
                }
                StatusText = "Last server did not answer. Choose another option below.";
            }
            catch
            {
                StatusText = "Last server did not answer. Choose another option below.";
            }
            finally { Busy = false; }
        }

        _ = QuietScanAsync();
    }

    public async Task QuietScanAsync()
    {
        try
        {
            StatusText = "Looking for Workshop OS on this Wi‑Fi…";
            FoundServers.Clear();
            var found = await ServerDiscovery.ScanLanAsync(TimeSpan.FromSeconds(4));
            foreach (var server in found) FoundServers.Add($"{server.ShopName} · {server.Url}");
            HasFoundServers = FoundServers.Count > 0;

            if (found.Count == 1 && !_settings.HasServerUrl)
            {
                ServerUrl = found[0].Url;
                StatusText = $"Found {found[0].ShopName}. Connecting…";
                await ConnectToUrlAsync(found[0].Url, quiet: true);
                return;
            }

            if (found.Count == 1)
            {
                ServerUrl = found[0].Url;
                StatusText = $"Found {found[0].ShopName} on this network.";
                PrimaryActionLabel = $"Connect to {found[0].ShopName}";
            }
            else if (found.Count > 1)
            {
                StatusText = $"Found {found.Count} workshops. Tap one, or use This PC.";
            }
            else
            {
                StatusText = "No workshop found yet. Use This PC if the server runs here, or enter the address.";
            }
        }
        catch
        {
            StatusText = "Ready when you are.";
        }
    }

    [RelayCommand]
    private async Task UseThisPcAsync()
    {
        ServerUrl = ClientBrand.DefaultServerUrl;
        await ConnectAsync();
    }

    [RelayCommand]
    private async Task UseSavedAsync()
    {
        if (!_settings.HasServerUrl) return;
        ServerUrl = _settings.ServerUrl!;
        await ConnectAsync();
    }

    [RelayCommand]
    private async Task FindOnWifiAsync()
    {
        Busy = true; Error = null;
        StatusText = "Scanning this Wi‑Fi for Workshop OS…";
            FoundServers.Clear();
            HasFoundServers = false;
        try
        {
            var found = await ServerDiscovery.ScanLanAsync(TimeSpan.FromSeconds(8));
            foreach (var server in found) FoundServers.Add($"{server.ShopName} · {server.Url}");
            HasFoundServers = FoundServers.Count > 0;
            if (found.Count == 0)
            {
                Error = "No Workshop OS server answered on this Wi‑Fi. Start the API, or enter the address.";
                StatusText = null;
                return;
            }
            ServerUrl = found[0].Url;
            if (found.Count == 1)
            {
                StatusText = $"Found {found[0].ShopName}. Connecting…";
                await ConnectToUrlAsync(found[0].Url);
                return;
            }
            StatusText = $"Found {found.Count} workshops. Tap the one you want.";
            PrimaryActionLabel = "Connect";
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { Busy = false; }
    }

    [RelayCommand]
    private void ToggleAdvanced()
    {
        ShowAdvanced = !ShowAdvanced;
        OnPropertyChanged(nameof(AdvancedVisibility));
    }

    partial void OnHasSavedServerChanged(bool value) => OnPropertyChanged(nameof(SavedServerVisibility));
    partial void OnHasFoundServersChanged(bool value) => OnPropertyChanged(nameof(FoundServersVisibility));
    partial void OnHasRecentServersChanged(bool value) => OnPropertyChanged(nameof(RecentServersVisibility));
    partial void OnShowAdvancedChanged(bool value) => OnPropertyChanged(nameof(AdvancedVisibility));

    [RelayCommand]
    private async Task ConnectAsync()
    {
        await ConnectToUrlAsync(ServerUrl);
    }

    public async Task ConnectToFoundAsync(string labelOrUrl)
    {
        var url = labelOrUrl.Contains(" · ", StringComparison.Ordinal)
            ? labelOrUrl.Split(" · ", 2)[^1]
            : labelOrUrl;
        ServerUrl = url;
        await ConnectToUrlAsync(url);
    }

    public async Task ConnectToRecentAsync(string url)
    {
        ServerUrl = url;
        await ConnectToUrlAsync(url);
    }

    private async Task ConnectToUrlAsync(string rawUrl, bool quiet = false)
    {
        Busy = true;
        if (!quiet) Error = null;
        try
        {
            var url = ServerDiscovery.NormalizeUrl(rawUrl);
            ServerUrl = url;
            StatusText = quiet ? StatusText : "Connecting…";
            var probe = await ServerDiscovery.ProbeAsync(url, TimeSpan.FromSeconds(2.5));
            if (probe is null)
                throw new InvalidOperationException("That address did not answer. Check the workshop server is running, and that this PC is on the same network.");

            _settings.RememberServer(probe.Url, probe.ShopName);
            HasSavedServer = true;
            SavedServerLabel = $"{probe.ShopName} · {probe.Url}";
            await _api.PingAsync();

            var frame = App.MainWindowInstance is MainWindow w ? w.AppRootFrame : null;
            if (frame is null) return;

            if (probe.SetupNeeded)
            {
                StatusText = $"{probe.ShopName} is ready — create the owner account.";
                frame.Navigate(typeof(SetupPage));
                return;
            }

            if (!string.IsNullOrWhiteSpace(_settings.AccessToken))
            {
                try
                {
                    await _api.MeAsync();
                    StatusText = $"Signed in to {probe.ShopName}.";
                    frame.Navigate(typeof(ShellPage));
                    return;
                }
                catch
                {
                    /* fall through to login */
                }
            }

            StatusText = $"Connected to {probe.ShopName}. Sign in to continue.";
            frame.Navigate(typeof(LoginPage));
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            StatusText = null;
        }
        finally { Busy = false; }
    }
}

public partial class SetupViewModel : ObservableObject
{
    private readonly ApiClient _api;
    public SetupViewModel(ApiClient api) => _api = api;

    [ObservableProperty] private string name = "";
    [ObservableProperty] private string email = "";
    [ObservableProperty] private string password = "";
    [ObservableProperty] private string? error;
    [ObservableProperty] private bool busy;

    [RelayCommand]
    private async Task CreateAsync()
    {
        Busy = true; Error = null;
        try
        {
            await _api.SetupOwnerAsync(Name.Trim(), Email.Trim(), Password);
            await _api.LoginAsync(Email.Trim(), Password);
            if (App.MainWindowInstance is MainWindow w) w.AppRootFrame.Navigate(typeof(ShellPage));
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { Busy = false; }
    }
}

public partial class LoginViewModel : ObservableObject
{
    private readonly IAppSettingsStore _settings;
    private readonly ApiClient _api;

    public LoginViewModel(IAppSettingsStore settings, ApiClient api)
    {
        _settings = settings;
        _api = api;
        Email = settings.RememberedEmail ?? "";
        RememberEmail = settings.RememberEmail;
        ConnectedLabel = string.IsNullOrWhiteSpace(settings.LastShopName)
            ? $"Sign in · {settings.ServerUrl ?? ClientBrand.DefaultServerUrl}"
            : $"Connected to {settings.LastShopName}. Sign in to continue.";
    }

    [ObservableProperty] private string connectedLabel = "";
    [ObservableProperty] private string email = "";
    [ObservableProperty] private string password = "";
    [ObservableProperty] private bool rememberEmail = true;
    [ObservableProperty] private string? error;
    [ObservableProperty] private bool busy;

    [RelayCommand]
    private async Task LoginAsync()
    {
        Busy = true; Error = null;
        try
        {
            _settings.RememberEmail = RememberEmail;
            await _api.LoginAsync(Email.Trim(), Password);
            if (App.MainWindowInstance is MainWindow w) w.AppRootFrame.Navigate(typeof(ShellPage));
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { Busy = false; }
    }

    [RelayCommand]
    private void ChangeServer()
    {
        _settings.ClearConnection();
        if (App.MainWindowInstance is MainWindow w) w.AppRootFrame.Navigate(typeof(ServerConnectPage));
    }
}

public partial class ShellViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly AuthSession _session;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(4) };

    public ShellViewModel(ApiClient api, AuthSession session)
    {
        _api = api;
        _session = session;
        UserDisplay = session.User is null ? "" : $"{session.User.Name} · {session.User.Role}";
        BrandTitle = ClientBrand.AppName;
        BusinessName = ClientBrand.BusinessName;
        _api.Changed += RefreshBanner;
        _timer.Tick += async (_, _) =>
        {
            var up = await _api.PingAsync();
            if (up) await _api.FlushOfflineAsync();
            RefreshBanner();
        };
        _timer.Start();
        RefreshBanner();
    }

    [ObservableProperty] private string brandTitle = "";
    [ObservableProperty] private string businessName = "";
    [ObservableProperty] private string userDisplay = "";
    [ObservableProperty] private string searchQuery = "";
    [ObservableProperty] private bool isBannerOpen;
    [ObservableProperty] private string bannerTitle = "";
    [ObservableProperty] private string bannerMessage = "";

    private void RefreshBanner()
    {
        if (!_api.IsOnline)
        {
            IsBannerOpen = true;
            BannerTitle = "Offline";
            BannerMessage = _api.PendingOffline > 0
                ? $"{_api.PendingOffline} change(s) will sync when the server answers. Payments and POS need a live server."
                : "Showing cached data. Notes, tray, checks, and timers can be queued.";
            return;
        }
        if (!string.IsNullOrWhiteSpace(_api.LastError))
        {
            IsBannerOpen = true;
            BannerTitle = "Sync paused";
            BannerMessage = _api.LastError!;
            return;
        }
        if (_api.PendingOffline > 0)
        {
            IsBannerOpen = true;
            BannerTitle = "Syncing";
            BannerMessage = $"{_api.PendingOffline} queued change(s) waiting.";
            return;
        }
        IsBannerOpen = false;
    }

    [RelayCommand]
    private async Task LogoutAsync()
    {
        _timer.Stop();
        await _api.LogoutAsync();
        if (App.MainWindowInstance is MainWindow w) w.AppRootFrame.Navigate(typeof(LoginPage));
    }
}

public partial class JobsViewModel : ObservableObject
{
    private readonly ApiClient _api;
    public JobsViewModel(ApiClient api) => _api = api;

    public ObservableCollection<JobRowDto> Jobs { get; } = new();
    [ObservableProperty] private string query = "";
    [ObservableProperty] private string filter = "";
    [ObservableProperty] private string? error;
    [ObservableProperty] private bool busy;

    [RelayCommand]
    private async Task LoadAsync()
    {
        Busy = true; Error = null;
        try
        {
            var result = await _api.GetJobsAsync(string.IsNullOrWhiteSpace(Query) ? null : Query, string.IsNullOrWhiteSpace(Filter) ? null : Filter);
            Jobs.Clear();
            foreach (var job in result.Jobs) Jobs.Add(job);
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { Busy = false; }
    }
}

public partial class NewJobViewModel : ObservableObject
{
    private readonly ApiClient _api;
    public NewJobViewModel(ApiClient api) => _api = api;

    public Action<string>? Created { get; set; }
    [ObservableProperty] private string customerName = "";
    [ObservableProperty] private string customerPhone = "";
    [ObservableProperty] private string make = "Apple";
    [ObservableProperty] private string model = "";
    [ObservableProperty] private string fault = "";
    [ObservableProperty] private string intakeMode = "assessment";
    [ObservableProperty] private string? error;
    [ObservableProperty] private bool busy;

    [RelayCommand]
    private async Task CreateAsync()
    {
        Busy = true; Error = null;
        try
        {
            var customer = await _api.CreateCustomerAsync(CustomerName.Trim(), CustomerPhone.Trim());
            var job = await _api.CreateJobAsync(new
            {
                customerId = customer.Id,
                deviceType = "phone",
                brand = Make.Trim(),
                model = Model.Trim(),
                fault = Fault.Trim(),
                intakeMode = IntakeMode == "accepted" ? "repair" : "assessment",
                damage = "",
                accessories = "",
                imei = "",
                serialNumber = ""
            });
            Created?.Invoke(job.Id);
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { Busy = false; }
    }
}

public partial class JobDetailViewModel : ObservableObject
{
    private readonly ApiClient _api;
    public JobDetailViewModel(ApiClient api) => _api = api;

    public string JobId { get; set; } = "";
    [ObservableProperty] private JobBundleDto? bundle;
    [ObservableProperty] private string noteText = "";
    [ObservableProperty] private string trayLocation = "";
    [ObservableProperty] private string scanBarcode = "";
    [ObservableProperty] private string collectorName = "";
    [ObservableProperty] private string statusText = "";
    [ObservableProperty] private string customerName = "";
    [ObservableProperty] private string customerPhone = "";
    [ObservableProperty] private string faultText = "";
    [ObservableProperty] private string moneyText = "";
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;
    [ObservableProperty] private bool busy;
    public ObservableCollection<string> QuoteLines { get; } = new();
    public ObservableCollection<string> Payments { get; } = new();
    public ObservableCollection<CheckDto> Checks { get; } = new();

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (string.IsNullOrWhiteSpace(JobId)) return;
        Busy = true; Error = null;
        try
        {
            Bundle = await _api.GetJobAsync(JobId);
            StatusText = $"{Bundle.Job.Number} · {Bundle.Job.Model} · {Bundle.Job.Status}";
            CustomerName = Bundle.Customer.Name;
            CustomerPhone = Bundle.Customer.Phone;
            FaultText = Bundle.Job.Fault ?? "";
            MoneyText = $"Parts {Money.Aud(Bundle.Money.PartsCents)} · Labour {Money.Aud(Bundle.Money.LabourCents)} · Total {Money.Aud(Bundle.Money.TotalCents)} · Due {Money.Aud(Bundle.Money.RepairDueCents + Bundle.Money.DiagnosticDueCents)}";
            TrayLocation = Bundle.Job.Tray ?? "";
            QuoteLines.Clear();
            foreach (var line in Bundle.Quote?.Lines ?? [])
                QuoteLines.Add($"{line.Description} · {line.Qty} · {Money.Aud(line.UnitCents * line.Qty)}");
            Payments.Clear();
            foreach (var p in Bundle.Payments)
                Payments.Add($"{p.Kind} · {Money.Aud(p.AmountCents)} · {p.Status} · {p.Method}" + (p.Sandbox == 1 ? " · sandbox" : ""));
            Checks.Clear();
            foreach (var c in Bundle.Checks) Checks.Add(c);
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { Busy = false; }
    }

    [RelayCommand] private async Task SaveNoteAsync()
    {
        try { await _api.AddNoteAsync(JobId, NoteText); NoteText = ""; Info = "Note saved."; await LoadAsync(); }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task MoveTrayAsync()
    {
        try { await _api.MoveTrayAsync(JobId, TrayLocation.Trim()); Info = $"Moved to {TrayLocation}."; await LoadAsync(); }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task DeliverTermsAsync()
    {
        try { await _api.DeliverTermsAsync(JobId); Info = "Terms recorded as given in person."; await LoadAsync(); }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task ScanPartAsync()
    {
        try { await _api.ScanQuoteAsync(JobId, ScanBarcode.Trim()); ScanBarcode = ""; Info = "Part added."; await LoadAsync(); }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task IssueQuoteAsync()
    {
        try { await _api.IssueQuoteAsync(JobId); Info = "Quote issued."; await LoadAsync(); }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task ApproveQuoteAsync()
    {
        try { await _api.ApproveQuoteAsync(JobId); Info = "Quote approved."; await LoadAsync(); }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task DiagnosticPayAsync()
    {
        try { await _api.DiagnosticPayAsync(JobId, 3000); Info = "Diagnostic payment saved."; await LoadAsync(); }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task SquarePayAsync()
    {
        try
        {
            if (Bundle?.Invoice?.Id is null) throw new InvalidOperationException("No invoice yet.");
            var checkout = await _api.TerminalPayAsync(Bundle.Invoice.Id);
            Info = $"Square checkout {checkout.Status} · {checkout.Mode} · {Money.Aud(checkout.AmountCents)}";
            if (checkout.Mode == "sandbox")
            {
                await _api.ConfirmSandboxAsync(checkout.CheckoutId);
                Info = "Sandbox payment confirmed.";
            }
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task ReadyAsync()
    {
        try { await _api.MarkReadyAsync(JobId); Info = "Ready for pickup."; await LoadAsync(); }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task HandoverAsync()
    {
        try { await _api.HandoverAsync(JobId, CollectorName.Trim()); Info = "Handed over."; await LoadAsync(); }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task SigningLinkAsync()
    {
        try
        {
            var link = await _api.SigningLinkAsync(JobId);
            Info = link.LocalOnly ? $"Local signing link: {link.Url}" : $"Customer link: {link.Url}";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task SetCheckAsync(string checkId, string result)
    {
        try { await _api.RecordCheckAsync(JobId, checkId, result); await LoadAsync(); }
        catch (Exception ex) { Error = ex.Message; }
    }
}

public partial class CustomersViewModel : ObservableObject
{
    private readonly ApiClient _api;
    public CustomersViewModel(ApiClient api) => _api = api;
    public ObservableCollection<CustomerDto> Customers { get; } = new();
    [ObservableProperty] private string query = "";
    [ObservableProperty] private string name = "";
    [ObservableProperty] private string phone = "";
    [ObservableProperty] private string? error;

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var result = await _api.GetCustomersAsync(string.IsNullOrWhiteSpace(Query) ? null : Query);
            Customers.Clear();
            foreach (var c in result.Customers) Customers.Add(c);
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        try
        {
            await _api.CreateCustomerAsync(Name.Trim(), Phone.Trim());
            Name = ""; Phone = "";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}

public partial class InventoryViewModel : ObservableObject
{
    private readonly ApiClient _api;
    public InventoryViewModel(ApiClient api) => _api = api;
    public ObservableCollection<PartDto> Parts { get; } = new();
    [ObservableProperty] private string query = "";
    [ObservableProperty] private string? error;

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var result = await _api.GetPartsAsync(string.IsNullOrWhiteSpace(Query) ? null : Query);
            Parts.Clear();
            foreach (var p in result.Parts) Parts.Add(p);
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}

public partial class PosViewModel : ObservableObject
{
    private readonly ApiClient _api;
    public PosViewModel(ApiClient api) => _api = api;
    public ObservableCollection<string> Lines { get; } = new();
    [ObservableProperty] private string barcode = "";
    [ObservableProperty] private string? saleId;
    [ObservableProperty] private string totalText = "Total A$0.00";
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;

    [RelayCommand]
    private async Task ScanAsync()
    {
        try
        {
            var result = await _api.PosScanAsync(Barcode.Trim(), SaleId);
            SaleId = result.Sale.Id;
            Lines.Clear();
            long labour = 0;
            foreach (var line in result.Lines)
            {
                Lines.Add($"{line.Description} · {line.Qty} · {Money.Aud(line.UnitCents * line.Qty)}");
                if (line.Kind == "labour") labour += line.UnitCents * line.Qty;
            }
            TotalText = $"Labour {Money.Aud(labour)} · Total {Money.Aud(result.TotalCents)}";
            Barcode = "";
            Info = "Part added. No labour was selected.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task PayCashAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(SaleId)) throw new InvalidOperationException("Scan a part first.");
            await _api.PosPayAsync(SaleId);
            Info = "Sale paid.";
            SaleId = null; Lines.Clear(); TotalText = "Total A$0.00";
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}

public partial class SettingsViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly IAppSettingsStore _settings;
    private readonly AuthSession _session;
    private string _shopAddress = "";
    private string _shopEmail = "";
    private string _shopAbn = "";

    public SettingsViewModel(ApiClient api, IAppSettingsStore settings, AuthSession session)
    {
        _api = api;
        _settings = settings;
        _session = session;
        IsOwner = string.Equals(session.User?.Role, "owner", StringComparison.OrdinalIgnoreCase);
        ConnectionSummary = BuildConnectionSummary(settings.LastShopName, settings.ServerUrl);
    }

    [ObservableProperty] private bool isOwner;
    [ObservableProperty] private string connectionSummary = "";
    [ObservableProperty] private string squareSummary = "";
    [ObservableProperty] private string shopName = "";
    [ObservableProperty] private string shopPhone = "";
    [ObservableProperty] private string termsBody = "";
    [ObservableProperty] private string termsStatus = "No published terms yet.";
    [ObservableProperty] private bool legalReviewConfirmed;
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;

    public Visibility OwnerVisibility => IsOwner ? Visibility.Visible : Visibility.Collapsed;

    partial void OnIsOwnerChanged(bool value) => OnPropertyChanged(nameof(OwnerVisibility));

    [RelayCommand]
    private async Task LoadAsync()
    {
        Error = null;
        try
        {
            IsOwner = string.Equals(_session.User?.Role, "owner", StringComparison.OrdinalIgnoreCase);
            var settings = await _api.GetSettingsAsync();
            ShopName = settings.Shop.Name;
            ShopPhone = settings.Shop.Phone;
            _shopAddress = settings.Shop.Address;
            _shopEmail = settings.Shop.Email;
            _shopAbn = settings.Shop.Abn;
            TermsBody = settings.Terms.Draft?.Body ?? "";
            var published = settings.Terms.Published.FirstOrDefault();
            TermsStatus = published is null
                ? "No published terms yet."
                : $"Published version {published.Version}.";
            SquareSummary = settings.Square.LiveTerminalEnabled
                ? "Square: live Terminal is on."
                : $"Square: {settings.Square.Mode}.";
            ConnectionSummary = BuildConnectionSummary(settings.Shop.Name, _settings.ServerUrl);
            _settings.LastShopName = settings.Shop.Name;
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private void ChangeServer()
    {
        if (App.MainWindowInstance is MainWindow w)
            w.AppRootFrame.Navigate(typeof(ServerConnectPage));
    }

    [RelayCommand]
    private async Task SaveShopAsync()
    {
        Info = null; Error = null;
        try
        {
            await _api.SaveShopAsync(new
            {
                name = ShopName.Trim(),
                phone = ShopPhone.Trim(),
                email = _shopEmail,
                address = _shopAddress,
                abn = _shopAbn,
            });
            ConnectionSummary = BuildConnectionSummary(ShopName, _settings.ServerUrl);
            _settings.LastShopName = ShopName.Trim();
            Info = "Shop saved.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveTermsAsync()
    {
        Info = null; Error = null;
        try
        {
            await _api.SaveTermsDraftAsync(TermsBody);
            Info = "Draft saved.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task PublishTermsAsync()
    {
        Info = null; Error = null;
        try
        {
            if (!LegalReviewConfirmed)
                throw new InvalidOperationException("Confirm the Queensland legal review before publishing.");
            await _api.PublishTermsAsync(true);
            Info = "Terms published.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private static string BuildConnectionSummary(string? shop, string? url) =>
        $"{(string.IsNullOrWhiteSpace(shop) ? "Workshop OS" : shop)} · {url ?? ClientBrand.DefaultServerUrl}";
}
