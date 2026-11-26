using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.Views;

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
    }

    [ObservableProperty] private string serverUrl = "";
    [ObservableProperty] private string? error;
    [ObservableProperty] private bool busy;

    [RelayCommand]
    private async Task ConnectAsync()
    {
        Busy = true; Error = null;
        try
        {
            _settings.ServerUrl = ServerUrl.Trim().TrimEnd('/');
            if (!await _api.PingAsync())
                throw new InvalidOperationException("That address did not answer. Check the workshop server is running.");
            var setup = await _api.GetSetupAsync();
            var frame = App.MainWindowInstance is MainWindow w ? w.AppRootFrame : null;
            if (frame is null) return;
            if (setup.Needed) frame.Navigate(typeof(SetupPage));
            else if (!string.IsNullOrWhiteSpace(_settings.AccessToken))
            {
                try
                {
                    await _api.MeAsync();
                    frame.Navigate(typeof(ShellPage));
                }
                catch { frame.Navigate(typeof(LoginPage)); }
            }
            else frame.Navigate(typeof(LoginPage));
        }
        catch (Exception ex) { Error = ex.Message; }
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
    }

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
    public SettingsViewModel(ApiClient api, IAppSettingsStore settings)
    {
        _api = api;
        _settings = settings;
        ServerUrl = settings.ServerUrl ?? ClientBrand.DefaultServerUrl;
    }

    [ObservableProperty] private string serverUrl = "";
    [ObservableProperty] private string shopName = "";
    [ObservableProperty] private string shopPhone = "";
    [ObservableProperty] private string shopAddress = "";
    [ObservableProperty] private string shopEmail = "";
    [ObservableProperty] private string shopAbn = "";
    [ObservableProperty] private string termsBody = "";
    [ObservableProperty] private string squareMode = "";
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var settings = await _api.GetSettingsAsync();
            ShopName = settings.Shop.Name;
            ShopPhone = settings.Shop.Phone;
            ShopAddress = settings.Shop.Address;
            ShopEmail = settings.Shop.Email;
            ShopAbn = settings.Shop.Abn;
            TermsBody = settings.Terms.Draft?.Body ?? "";
            SquareMode = settings.Square.Mode;
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveShopAsync()
    {
        try
        {
            _settings.ServerUrl = ServerUrl.Trim().TrimEnd('/');
            await _api.SaveShopAsync(new { name = ShopName, address = ShopAddress, phone = ShopPhone, email = ShopEmail, abn = ShopAbn });
            Info = "Shop saved.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveTermsAsync()
    {
        try { await _api.SaveTermsDraftAsync(TermsBody); Info = "Draft terms saved."; }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task PublishTermsAsync()
    {
        try { await _api.PublishTermsAsync(true); Info = "Terms published."; await LoadAsync(); }
        catch (Exception ex) { Error = ex.Message; }
    }
}
