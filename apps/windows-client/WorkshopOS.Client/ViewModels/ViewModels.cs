using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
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
        VersionLabel = ClientBrand.VersionLabel;
        HasSavedServer = settings.HasServerUrl;
        SavedServerLabel = settings.HasServerUrl
            ? FormatServerLabel(settings.LastShopName, settings.ServerUrl)
            : "";
        foreach (var url in settings.RecentServers ?? Array.Empty<string>())
        {
            if (string.IsNullOrWhiteSpace(url)) continue;
            RecentServers.Add(new ServerEntry { Label = url, Url = url });
        }
        HasRecentServers = RecentServers.Count > 0;
    }

    public ObservableCollection<ServerEntry> FoundServers { get; } = new();
    public ObservableCollection<ServerEntry> RecentServers { get; } = new();

    [ObservableProperty] private string serverUrl = "";
    [ObservableProperty] private string pairingCode = "";
    [ObservableProperty] private string? localPairingHint;
    [ObservableProperty] private string? error;
    [ObservableProperty] private string? statusText;
    [ObservableProperty] private string versionLabel = ClientBrand.VersionLabel;
    [ObservableProperty] private bool busy;
    [ObservableProperty] private bool hasSavedServer;
    [ObservableProperty] private string savedServerLabel = "";
    [ObservableProperty] private bool showAdvanced;
    [ObservableProperty] private bool hasFoundServers;
    [ObservableProperty] private bool hasRecentServers;
    [ObservableProperty] private string primaryActionLabel = "Continue";
    [ObservableProperty] private bool showLocalReset;

    private static string FormatServerLabel(string? shopName, string? url)
    {
        var shop = string.IsNullOrWhiteSpace(shopName) || shopName == "TechBench NQ" ? "Workshop" : shopName.Trim();
        return $"{shop} · {url}";
    }

    public Visibility SavedServerVisibility => HasSavedServer ? Visibility.Visible : Visibility.Collapsed;
    public Visibility FoundServersVisibility => HasFoundServers ? Visibility.Visible : Visibility.Collapsed;
    public Visibility RecentServersVisibility => HasRecentServers ? Visibility.Visible : Visibility.Collapsed;
    public Visibility AdvancedVisibility => ShowAdvanced ? Visibility.Visible : Visibility.Collapsed;
    public Visibility LocalResetVisibility => ShowLocalReset ? Visibility.Visible : Visibility.Collapsed;

    public async Task BootstrapAsync()
    {
        StatusText = AppStartup.SafeMode
            ? "Safe Mode — automatic reconnect and Wi‑Fi scan are off."
            : "Checking for your workshop...";
        Error = null;

        if (AppStartup.SafeMode)
        {
            StatusText = "Safe Mode. Pick a saved server or enter an address — nothing connects automatically.";
            return;
        }

        if (_settings.HasServerUrl)
        {
            Busy = true;
            try
            {
                AppStartup.SetStage(StartupStage.ServerConnect);
                var saved = ServerDiscovery.NormalizeUrl(_settings.ServerUrl);
                var probe = await ServerDiscovery.ProbeAsync(saved, TimeSpan.FromSeconds(1.5));
                if (probe is not null)
                {
                    StatusText = $"Reconnecting to {NeutralShopName(probe.ShopName)}...";
                    await ConnectToUrlAsync(probe.Url, quiet: true);
                    return;
                }
                StatusText = "Last server did not answer. Choose another option below.";
            }
            catch (Exception ex)
            {
                CrashLog.Write(ex, "ServerConnectViewModel.BootstrapAsync");
                StatusText = "Last server did not answer. Choose another option below.";
                Error = FriendlyConnectError(ex);
            }
            finally { Busy = false; }
        }

        try
        {
            await QuietScanAsync();
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "ServerConnectViewModel.QuietScanAsync");
            StatusText = "Ready when you are.";
        }
    }

    public async Task QuietScanAsync()
    {
        try
        {
            if (AppStartup.SafeMode)
            {
                StatusText = "Safe Mode — Wi‑Fi search skipped.";
                return;
            }
            StatusText = "Listening for Workshop OS on this network (UDP)…";
            FoundServers.Clear();
            var found = await ServerDiscovery.ScanLanAsync(TimeSpan.FromSeconds(5));
            foreach (var server in found)
            {
                var ver = string.IsNullOrWhiteSpace(server.Version) ? "" : $" · v{server.Version}";
                FoundServers.Add(new ServerEntry
                {
                    Label = $"{NeutralShopName(server.ShopName)} · {server.Url}{ver}",
                    Url = server.Url,
                });
            }
            HasFoundServers = FoundServers.Count > 0;

            // Never auto-connect to an unexpected server identity — only reconnect to a saved URL.
            if (found.Count == 1)
            {
                ServerUrl = found[0].Url;
                StatusText = $"Found {NeutralShopName(found[0].ShopName)} on this network. Tap Connect when ready.";
                PrimaryActionLabel = $"Connect to {NeutralShopName(found[0].ShopName)}";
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

    partial void OnShowLocalResetChanged(bool value) => OnPropertyChanged(nameof(LocalResetVisibility));

    [RelayCommand]
    private async Task UseThisPcAsync()
    {
        Busy = true;
        Error = null;
        ShowLocalReset = false;
        StatusText = "Opening this PC for first-time setup…";
        try
        {
            var url = ClientBrand.DefaultServerUrl;
            ServerUrl = url;
            var probe = await ServerDiscovery.ProbeAsync(url, TimeSpan.FromSeconds(2.5));
            if (probe is null)
                throw new InvalidOperationException(
                    "Nothing answered on this PC at http://127.0.0.1:4781. In the workshop-os folder run: powershell -ExecutionPolicy Bypass -File .\\scripts\\start-server-windows.ps1  (installs Node if needed, then starts the API). Or: npm run dev / docker compose up -d --build.");

            var shopName = NeutralShopName(probe.ShopName);
            _settings.RememberServer(probe.Url, shopName);
            _settings.ClearTokens();
            HasSavedServer = true;
            SavedServerLabel = FormatServerLabel(shopName, probe.Url);
            await _api.PingAsync();
            try
            {
                var discovery = await _api.GetDiscoveryAsync();
                LocalPairingHint = string.IsNullOrWhiteSpace(discovery.PairingCode)
                    ? null
                    : $"Pairing code on this server: {discovery.PairingCode}";
            }
            catch { LocalPairingHint = null; }

            var setup = await _api.GetSetupAsync();
            var frame = App.MainWindowInstance is MainWindow w ? w.AppRootFrame : null;
            if (frame is null) return;

            if (setup.Needed || probe.SetupNeeded)
            {
                StatusText = "No owner account yet - create one in the setup wizard.";
                frame.Navigate(typeof(SetupPage));
                return;
            }

            // Local DB already has people from an earlier run — never invent an account, but offer a clean wizard.
            ShowLocalReset = true;
            StatusText = "This PC already has a workshop. Sign in, or erase accounts and run the setup wizard.";
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            StatusText = null;
        }
        finally { Busy = false; }
    }

    private static string NeutralShopName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Equals("TechBench NQ", StringComparison.OrdinalIgnoreCase))
            return "Workshop";
        return name.Trim();
    }

    [RelayCommand]
    private async Task ResetLocalAndSetupAsync()
    {
        Busy = true; Error = null;
        try
        {
            try
            {
                await _api.ResetLocalSetupAsync();
            }
            catch (Exception apiEx) when (LocalServerWipe.IsLocalUrl(_settings.ServerUrl ?? ServerUrl))
            {
                // Old API without erase routes: wipe the local PGlite folder instead.
                StatusText = "API erase unavailable - wiping local database folder...";
                var (wiped, detail) = LocalServerWipe.TryWipePglite();
                if (!wiped) throw new InvalidOperationException(detail, apiEx);
                StatusText = detail;
                _settings.ClearTokens();
                _settings.LastShopName = null;
                ShowLocalReset = false;
                LocalPairingHint = null;
                Error = null;
                // Stay on connect so the user can restart the API and tap Use this PC.
                return;
            }

            _settings.ClearTokens();
            _settings.LastShopName = null;
            ShowLocalReset = false;
            LocalPairingHint = null;
            StatusText = "Accounts erased. Create the owner account.";
            if (App.MainWindowInstance is MainWindow w)
                w.AppRootFrame.Navigate(typeof(SetupPage));
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            StatusText = null;
        }
        finally { Busy = false; }
    }

    [RelayCommand]
    private async Task PairWithCodeAsync()
    {
        Busy = true; Error = null;
        StatusText = "Looking for that pairing code on this Wi-Fi...";
        try
        {
            var code = ServerDiscovery.NormalizePairingCode(PairingCode);
            if (string.IsNullOrWhiteSpace(code))
                throw new InvalidOperationException("Enter a pairing code like WOS-ABCD (shown on the server at /connect).");

            // If the paste line included a URL, use it directly.
            var parts = PairingCode.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length >= 2 && parts[^1].Contains("://", StringComparison.Ordinal))
            {
                await ConnectToUrlAsync(parts[^1]);
                return;
            }

            var match = await ServerDiscovery.FindByPairingCodeAsync(code, TimeSpan.FromSeconds(10));
            if (match is null)
                throw new InvalidOperationException("No Workshop OS server with that pairing code answered on this Wi-Fi. Check the code on http://<server>:4781/connect");

            ServerUrl = match.Url;
            StatusText = $"Found {NeutralShopName(match.ShopName)}. Connecting...";
            await ConnectToUrlAsync(match.Url);
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            StatusText = null;
        }
        finally { Busy = false; }
    }

    [RelayCommand]
    private void SignInOnThisPc()
    {
        ShowLocalReset = false;
        if (App.MainWindowInstance is MainWindow w)
            w.AppRootFrame.Navigate(typeof(LoginPage));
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
            foreach (var server in found)
            {
                FoundServers.Add(new ServerEntry
                {
                    Label = $"{NeutralShopName(server.ShopName)} · {server.Url}",
                    Url = server.Url,
                });
            }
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

    public async Task ConnectToFoundAsync(ServerEntry entry)
    {
        ServerUrl = entry.Url;
        await ConnectToUrlAsync(entry.Url);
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
        string? shopName = null;
        Type? pendingPage = null;
        try
        {
            var url = ServerDiscovery.NormalizeUrl(rawUrl);
            ServerUrl = url;
            StatusText = quiet ? StatusText : "Connecting…";
            var probe = await ServerDiscovery.ProbeAsync(url, TimeSpan.FromSeconds(3.5));
            if (probe is null)
                throw new InvalidOperationException(
                    $"No Workshop OS API answered at {url}. On the server PC run scripts\\start-server-windows.ps1, allow port 4781 through the firewall, and confirm both PCs are on the same network.");

            shopName = NeutralShopName(probe.ShopName);
            AppStartup.SetStage(StartupStage.VerifyServer);
            if (!string.IsNullOrWhiteSpace(probe.ApiCompatibility)
                && !string.Equals(probe.ApiCompatibility, ClientBrand.ApiCompatibility, StringComparison.OrdinalIgnoreCase)
                && !probe.ApiCompatibility.StartsWith(ClientBrand.ApiCompatibility, StringComparison.OrdinalIgnoreCase)
                && !ClientBrand.ApiCompatibility.StartsWith(probe.ApiCompatibility, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"This client ({ClientBrand.Version}, API {ClientBrand.ApiCompatibility}) is not compatible with server API {probe.ApiCompatibility}. Update client or server to the same 3.1 line.");
            }
            // Only persist after identity + health verification succeeded.
            _settings.RememberServer(probe.Url, shopName);
            HasSavedServer = true;
            SavedServerLabel = FormatServerLabel(shopName, probe.Url);
            // Do NOT mutate RecentServers/FoundServers here. Updating ItemsControl rows mid-connect
            // can throw WinUI InvalidCastException (IInspectable) and abort navigation even though
            // the server was saved. Recent list is reloaded from settings next time this page opens.

            if (!await _api.PingAsync())
                throw new InvalidOperationException("Server health check failed after probe.");

            AppStartup.SetStage(StartupStage.RestoreAuth);
            var setup = await _api.GetSetupAsync();
            if (setup.Needed || probe.SetupNeeded)
            {
                _settings.ClearTokens();
                StatusText = $"{shopName} is ready - create the owner account.";
                pendingPage = typeof(SetupPage);
            }
            else if (!string.IsNullOrWhiteSpace(_settings.AccessToken))
            {
                try
                {
                    var me = await _api.MeAsync();
                    if (me is null)
                        throw new InvalidOperationException("Session user missing.");
                    StatusText = $"Signed in to {shopName}.";
                    pendingPage = me.MustChangePassword ? typeof(AccountSetupPage) : typeof(ShellPage);
                }
                catch
                {
                    _settings.ClearTokens();
                    StatusText = $"Connected to {shopName}. Sign in to continue.";
                    pendingPage = typeof(LoginPage);
                }
            }
            else
            {
                StatusText = $"Connected to {shopName}. Sign in to continue.";
                pendingPage = typeof(LoginPage);
            }

            if (pendingPage is not null && !TryNavigateRoot(pendingPage))
            {
                // One deferred retry — WinUI sometimes casts during the same layout pass as connect.
                await Task.Yield();
                if (!TryNavigateRoot(pendingPage))
                    throw new InvalidOperationException("Connected, but the next screen could not open. Tap Continue again.");
            }
        }
        catch (InvalidCastException ex)
        {
            CrashLog.Write(ex, "ServerConnectViewModel.ConnectToUrlAsync.InvalidCast");
            // Server is already remembered — still try login/setup so the shop is usable.
            var fallback = pendingPage ?? typeof(LoginPage);
            if (TryNavigateRoot(fallback))
            {
                Error = null;
                StatusText = shopName is null
                    ? "Connected. Sign in to continue."
                    : $"Connected to {shopName}. Sign in to continue.";
                return;
            }
            Error = "Connected to the server, but the next screen glitched. Tap the saved server button or Continue again.";
            StatusText = null;
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "ServerConnectViewModel.ConnectToUrlAsync");
            Error = FriendlyConnectError(ex);
            StatusText = null;
        }
        finally { Busy = false; }
    }

    private static bool TryNavigateRoot(Type pageType)
    {
        try
        {
            if (App.Services.GetService<INavigationService>() is { } nav)
                return nav.NavigateRoot(pageType);
            if (App.MainWindowInstance is not MainWindow w) return false;
            return w.AppRootFrame.Navigate(pageType);
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, $"TryNavigateRoot({pageType.Name})");
            return false;
        }
    }

    [RelayCommand]
    private void StartSafeMode()
    {
        AppStartup.EnterSafeMode();
        Error = null;
        StatusText = "Safe Mode on. Automatic reconnect and background scan are disabled.";
        Busy = false;
    }

    [RelayCommand]
    private async Task CopyDiagnosticsAsync()
    {
        var report = CrashLog.BuildDiagnosticReport($"ConnectStatus={StatusText}; Error={Error}; ServerUrl={ServerUrl}");
        var data = new DataPackage();
        data.SetText(report);
        Clipboard.SetContent(data);
        StatusText = "Diagnostic report copied to the clipboard.";
        await Task.CompletedTask;
    }

    [RelayCommand]
    private async Task OpenLogFolderAsync()
    {
        try
        {
            Directory.CreateDirectory(CrashLog.LogDirectory);
            await Launcher.LaunchFolderPathAsync(CrashLog.LogDirectory);
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
    }

    private static string FriendlyConnectError(Exception ex)
    {
        var message = ex.Message ?? "";
        if (message.Contains("IInspectable", StringComparison.OrdinalIgnoreCase)
            || message.Contains("TextBlock", StringComparison.OrdinalIgnoreCase)
            || ex is InvalidCastException)
        {
            return "Connected to the server, but the next screen glitched. Tap the saved server button or Continue again.";
        }
        return message;
    }
}

public partial class SetupViewModel : ObservableObject
{
    private const int FinalStep = 7;
    private readonly ApiClient _api;
    private readonly IAppSettingsStore _settings;
    private readonly IThemeService _theme;

    public SetupViewModel(ApiClient api, IAppSettingsStore settings, IThemeService theme)
    {
        _api = api;
        _settings = settings;
        _theme = theme;
        ServerLabel = $"Connected to {settings.ServerUrl ?? ClientBrand.DefaultServerUrl}";
        RestoreDraft();
        ThemeIndex = ThemeService.Parse(settings.ThemeMode) switch
        {
            AppThemeMode.Light => 1,
            AppThemeMode.Dark => 2,
            _ => 0
        };
        RefreshStepCopy();
    }

    [ObservableProperty] private int step = 1;
    [ObservableProperty] private string stepTitle = "";
    [ObservableProperty] private string stepSubtitle = "";
    [ObservableProperty] private string nextLabel = "Continue";
    [ObservableProperty] private string backLabel = "Back";
    [ObservableProperty] private string serverLabel = "";
    [ObservableProperty] private string shopName = "";
    [ObservableProperty] private string shopPhone = "";
    [ObservableProperty] private string shopAddress = "";
    [ObservableProperty] private string shopAbn = "";
    [ObservableProperty] private string shopContactEmail = "";
    [ObservableProperty] private string name = "";
    [ObservableProperty] private string email = "";
    [ObservableProperty] private string password = "";
    [ObservableProperty] private string confirmPassword = "";
    [ObservableProperty] private string pin = "";
    [ObservableProperty] private string pinConfirm = "";
    [ObservableProperty] private bool skipPin;
    [ObservableProperty] private int operatingModeIndex = 1;
    [ObservableProperty] private bool mobileRepairs = true;
    [ObservableProperty] private bool laptopRepairs = true;
    [ObservableProperty] private bool consoleRepairs = true;
    [ObservableProperty] private bool refurbDevices = true;
    [ObservableProperty] private bool buybackTradeIns = true;
    [ObservableProperty] private bool gstRegistered = true;
    [ObservableProperty] private string diagnosticFeeDollars = "30";
    [ObservableProperty] private int diagnosticPolicyIndex;
    [ObservableProperty] private string primaryLocationCode = "FRONT";
    [ObservableProperty] private string primaryLocationName = "Front counter";
    [ObservableProperty] private int themeIndex;
    [ObservableProperty] private string? error;
    [ObservableProperty] private bool busy;

    public int StepMaximum => FinalStep;
    public Visibility Step1Visibility => Step == 1 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility Step2Visibility => Step == 2 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility Step3Visibility => Step == 3 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility Step4Visibility => Step == 4 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility Step5Visibility => Step == 5 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility Step6Visibility => Step == 6 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility Step7Visibility => Step == 7 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility BackVisibility => Step > 1 ? Visibility.Visible : Visibility.Collapsed;

    partial void OnStepChanged(int value)
    {
        RefreshStepCopy();
        PersistDraft();
        foreach (var p in new[]
                 {
                     nameof(Step1Visibility), nameof(Step2Visibility), nameof(Step3Visibility), nameof(Step4Visibility),
                     nameof(Step5Visibility), nameof(Step6Visibility), nameof(Step7Visibility), nameof(BackVisibility),
                 })
            OnPropertyChanged(p);
    }

    partial void OnThemeIndexChanged(int value)
    {
        _theme.Apply(value switch
        {
            1 => AppThemeMode.Light,
            2 => AppThemeMode.Dark,
            _ => AppThemeMode.System
        });
        PersistDraft();
    }

    private void RefreshStepCopy()
    {
        (StepTitle, StepSubtitle, NextLabel) = Step switch
        {
            1 => ("Your business", "Legal and contact details for quotes and receipts. Editable later in Settings.", "Continue"),
            2 => ("Secure owner account", "No default password. Use at least 10 characters.", "Continue"),
            3 => ("Quick PIN", "Optional on shared counter PCs.", "Continue"),
            4 => ("Operating mode", "Navigation layout and repair categories.", "Continue"),
            5 => ("Pricing & GST", "Default diagnostic fee and GST registration.", "Continue"),
            6 => ("Location & integrations", "Primary location name. Square, printers, comms, website, and backups are configured in Settings after setup.", "Continue"),
            _ => ("Finish", "Appearance for this PC, then create the owner account.", "Create owner and open shop"),
        };
    }

    private void RestoreDraft()
    {
        var json = _settings.SetupWizardDraftJson;
        if (string.IsNullOrWhiteSpace(json)) return;
        try
        {
            var draft = JsonSerializer.Deserialize<SetupWizardDraft>(json);
            if (draft == null) return;
            Step = Math.Clamp(draft.Step, 1, FinalStep);
            ShopName = draft.ShopName ?? "";
            ShopPhone = draft.ShopPhone ?? "";
            ShopAddress = draft.ShopAddress ?? "";
            ShopAbn = draft.ShopAbn ?? "";
            ShopContactEmail = draft.ShopContactEmail ?? "";
            Name = draft.Name ?? "";
            Email = draft.Email ?? "";
            OperatingModeIndex = draft.OperatingModeIndex;
            MobileRepairs = draft.MobileRepairs;
            LaptopRepairs = draft.LaptopRepairs;
            ConsoleRepairs = draft.ConsoleRepairs;
            RefurbDevices = draft.RefurbDevices;
            BuybackTradeIns = draft.BuybackTradeIns;
            GstRegistered = draft.GstRegistered;
            DiagnosticFeeDollars = draft.DiagnosticFeeDollars ?? "30";
            DiagnosticPolicyIndex = draft.DiagnosticPolicyIndex;
            PrimaryLocationCode = draft.PrimaryLocationCode ?? "FRONT";
            PrimaryLocationName = draft.PrimaryLocationName ?? "Front counter";
            SkipPin = draft.SkipPin;
        }
        catch { /* ignore */ }
    }

    private void PersistDraft()
    {
        _settings.SetupWizardDraftJson = JsonSerializer.Serialize(new SetupWizardDraft
        {
            Step = Step,
            ShopName = ShopName,
            ShopPhone = ShopPhone,
            ShopAddress = ShopAddress,
            ShopAbn = ShopAbn,
            ShopContactEmail = ShopContactEmail,
            Name = Name,
            Email = Email,
            OperatingModeIndex = OperatingModeIndex,
            MobileRepairs = MobileRepairs,
            LaptopRepairs = LaptopRepairs,
            ConsoleRepairs = ConsoleRepairs,
            RefurbDevices = RefurbDevices,
            BuybackTradeIns = BuybackTradeIns,
            GstRegistered = GstRegistered,
            DiagnosticFeeDollars = DiagnosticFeeDollars,
            DiagnosticPolicyIndex = DiagnosticPolicyIndex,
            PrimaryLocationCode = PrimaryLocationCode,
            PrimaryLocationName = PrimaryLocationName,
            SkipPin = SkipPin,
        });
    }

    private static bool IsWeakPassword(string password)
    {
        if (password.Length < 10 || password.Distinct().Count() < 4) return true;
        var lower = password.ToLowerInvariant();
        return lower.StartsWith("password") || lower.StartsWith("changeme") || lower.StartsWith("123456789");
    }

    private static string OperatingModeFromIndex(int index) => index switch
    {
        0 => "home_workshop",
        2 => "retail",
        3 => "multi_location",
        _ => "small_shop",
    };

    [RelayCommand]
    private void Back()
    {
        if (Step > 1) Step--;
        Error = null;
    }

    [RelayCommand]
    private async Task NextAsync()
    {
        Error = null;
        try
        {
            if (Step == 1)
            {
                if (string.IsNullOrWhiteSpace(ShopName)) throw new InvalidOperationException("Enter the shop name.");
                Step = 2;
                return;
            }
            if (Step == 2)
            {
                if (string.IsNullOrWhiteSpace(Name)) throw new InvalidOperationException("Enter your name.");
                if (string.IsNullOrWhiteSpace(Email) || !Email.Contains('@')) throw new InvalidOperationException("Enter a valid email.");
                if (Password.Length < 10 || IsWeakPassword(Password))
                    throw new InvalidOperationException("Choose a stronger password (10+ chars, not a common phrase).");
                if (Password != ConfirmPassword) throw new InvalidOperationException("Passwords do not match.");
                if (string.IsNullOrWhiteSpace(ShopContactEmail)) ShopContactEmail = Email.Trim();
                Step = 3;
                return;
            }
            if (Step == 3)
            {
                if (!SkipPin)
                {
                    var digits = new string(Pin.Where(char.IsDigit).ToArray());
                    if (digits.Length is < 4 or > 6) throw new InvalidOperationException("PIN must be 4–6 digits, or skip.");
                    if (Pin != PinConfirm) throw new InvalidOperationException("PINs do not match.");
                }
                Step = 4;
                return;
            }
            if (Step == 4) { Step = 5; return; }
            if (Step == 5)
            {
                if (!decimal.TryParse(DiagnosticFeeDollars, out var fee) || fee < 0)
                    throw new InvalidOperationException("Enter a valid diagnostic fee.");
                Step = 6;
                return;
            }
            if (Step == 6)
            {
                if (string.IsNullOrWhiteSpace(PrimaryLocationName))
                    throw new InvalidOperationException("Name the primary location.");
                Step = 7;
                return;
            }

            Busy = true;
            var pinToSend = SkipPin ? null : new string(Pin.Where(char.IsDigit).ToArray());
            _settings.RememberEmail = true;
            var session = await _api.SetupOwnerAsync(Name.Trim(), Email.Trim(), Password, pinToSend, ShopName.Trim(), ShopPhone.Trim());
            await ApplyWizardSettingsAsync((int)(decimal.Parse(DiagnosticFeeDollars) * 100));
            _settings.SetupWizardDraftJson = null;
            _settings.FirstRunComplete = true;
            _settings.RememberedEmail = Email.Trim();
            _settings.LastShopName = ShopName.Trim();
            if (!string.IsNullOrWhiteSpace(pinToSend) && !string.IsNullOrWhiteSpace(session.User?.Id))
            {
                _settings.PreferPinLogin = true;
                _settings.LastPinUserId = session.User.Id;
            }
            if (App.MainWindowInstance is MainWindow w) w.AppRootFrame.Navigate(typeof(ShellPage));
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { Busy = false; }
    }

    private async Task ApplyWizardSettingsAsync(int feeCents)
    {
        var contactEmail = string.IsNullOrWhiteSpace(ShopContactEmail) ? Email.Trim() : ShopContactEmail.Trim();
        await _api.SaveShopAsync(new
        {
            name = ShopName.Trim(),
            phone = ShopPhone.Trim(),
            email = contactEmail,
            address = ShopAddress.Trim(),
            abn = ShopAbn.Trim(),
        });
        await _api.SavePricingAsync(new { shopMarkupBps = 1000, gstRegistered = GstRegistered, gstRateBps = 1000, defaultLabourCents = 5000 });
        await _api.SaveDiagnosticAsync(new
        {
            feeCents,
            policy = DiagnosticPolicyIndex == 0 ? "apply_to_repair" : "keep_separate",
        });
        await _api.SaveBusinessModeFullAsync(
            OperatingModeFromIndex(OperatingModeIndex),
            new
            {
                mobileRepairs = MobileRepairs,
                laptopRepairs = LaptopRepairs,
                consoleRepairs = ConsoleRepairs,
                refurbishedDevices = RefurbDevices,
                buybackTradeIns = BuybackTradeIns,
            });
        try
        {
            await _api.CreateStorageLocationAsync(PrimaryLocationCode.Trim(), PrimaryLocationName.Trim());
        }
        catch { /* seed location may exist */ }
    }

    [RelayCommand]
    private void ChangeServer()
    {
        _settings.ClearConnection();
        if (App.MainWindowInstance is MainWindow w) w.AppRootFrame.Navigate(typeof(ServerConnectPage));
    }

    private sealed class SetupWizardDraft
    {
        public int Step { get; set; } = 1;
        public string? ShopName { get; set; }
        public string? ShopPhone { get; set; }
        public string? ShopAddress { get; set; }
        public string? ShopAbn { get; set; }
        public string? ShopContactEmail { get; set; }
        public string? Name { get; set; }
        public string? Email { get; set; }
        public int OperatingModeIndex { get; set; } = 1;
        public bool MobileRepairs { get; set; } = true;
        public bool LaptopRepairs { get; set; } = true;
        public bool ConsoleRepairs { get; set; } = true;
        public bool RefurbDevices { get; set; } = true;
        public bool BuybackTradeIns { get; set; } = true;
        public bool GstRegistered { get; set; } = true;
        public string? DiagnosticFeeDollars { get; set; } = "30";
        public int DiagnosticPolicyIndex { get; set; }
        public string? PrimaryLocationCode { get; set; }
        public string? PrimaryLocationName { get; set; }
        public bool SkipPin { get; set; }
    }
}

public partial class StaffPickItem : ObservableObject
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Role { get; init; } = "";
    public bool HasPin { get; init; }
    public string RoleLabel => Role switch
    {
        "owner" => "Owner",
        "admin" => "Admin",
        "manager" => "Manager",
        "counter" => "Counter",
        "technician" => "Technician",
        "inventory" => "Inventory",
        "accounts" => "Accounts",
        "trainee" => "Trainee",
        _ => Role
    };
    public string PinHint => HasPin ? "PIN ready" : "No PIN — use email";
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
        UsePinMode = settings.PreferPinLogin;
        AutoSubmitPinAfterSix = settings.AutoSubmitPinAfterSix;
        VersionLabel = ClientBrand.VersionLabel;
        ConnectedLabel = string.IsNullOrWhiteSpace(settings.LastShopName)
            ? $"Sign in · {settings.ServerUrl ?? ClientBrand.DefaultServerUrl}"
            : $"Connected to {settings.LastShopName}. Sign in to continue.";
        HelpText = "If this is a brand-new server, open it once with no accounts and the setup wizard will appear. Staff accounts are created by the owner in Settings → People.";
        RefreshModeUi();
    }

    public ObservableCollection<StaffPickItem> Staff { get; } = new();

    [ObservableProperty] private string connectedLabel = "";
    [ObservableProperty] private string versionLabel = ClientBrand.VersionLabel;
    [ObservableProperty] private string email = "";
    [ObservableProperty] private string password = "";
    [ObservableProperty] private string pin = "";
    [ObservableProperty] private bool rememberEmail = true;
    [ObservableProperty] private bool usePinMode;
    [ObservableProperty] private bool autoSubmitPinAfterSix;
    [ObservableProperty] private string modeLabel = "Signing in with PIN";
    [ObservableProperty] private string selectedStaffLabel = "Tap your name";
    [ObservableProperty] private string? selectedUserId;
    [ObservableProperty] private string staffHint = "";
    [ObservableProperty] private string? error;
    [ObservableProperty] private string? helpText;
    [ObservableProperty] private bool busy;
    [ObservableProperty] private bool mfaChallengeActive;
    [ObservableProperty] private string mfaCode = "";
    [ObservableProperty] private string? mfaUserLabel;
    private string? _mfaChallengeToken;
    private LoginResponseDto? _mfaPendingLogin;

    public Visibility PinModeVisibility => UsePinMode && !MfaChallengeActive ? Visibility.Visible : Visibility.Collapsed;
    public Visibility EmailModeVisibility => UsePinMode || MfaChallengeActive ? Visibility.Collapsed : Visibility.Visible;
    public Visibility MfaChallengeVisibility => MfaChallengeActive ? Visibility.Visible : Visibility.Collapsed;
    public Visibility PinEntryVisibility => !string.IsNullOrWhiteSpace(SelectedUserId) ? Visibility.Visible : Visibility.Collapsed;

    partial void OnUsePinModeChanged(bool value) => RefreshModeUi();
    partial void OnMfaChallengeActiveChanged(bool value)
    {
        RefreshModeUi();
        OnPropertyChanged(nameof(MfaChallengeVisibility));
    }
    partial void OnSelectedUserIdChanged(string? value) => OnPropertyChanged(nameof(PinEntryVisibility));

    private void RefreshModeUi()
    {
        ModeLabel = UsePinMode ? "Signing in with PIN" : "Signing in with email";
        OnPropertyChanged(nameof(PinModeVisibility));
        OnPropertyChanged(nameof(EmailModeVisibility));
        OnPropertyChanged(nameof(MfaChallengeVisibility));
    }

    public event Action? MfaCodeFocusRequested;
    /// <summary>Raised when the PIN box should clear and take focus (staff pick or failed PIN login).</summary>
    public event Action? PinFocusRequested;

    private void BeginMfaChallenge(LoginResponseDto pending)
    {
        _mfaChallengeToken = pending.ChallengeToken;
        _mfaPendingLogin = pending;
        var who = string.IsNullOrWhiteSpace(pending.User?.Name) ? "Your account" : pending.User!.Name;
        MfaUserLabel = $"{who} · enter authenticator code";
        MfaChallengeActive = true;
        MfaCode = "";
        Error = null;
        Password = "";
        Pin = "";
        MfaVerifyCommand.NotifyCanExecuteChanged();
        MfaCodeFocusRequested?.Invoke();
    }

    private void ClearMfaChallenge()
    {
        MfaChallengeActive = false;
        _mfaChallengeToken = null;
        _mfaPendingLogin = null;
        MfaCode = "";
        MfaUserLabel = null;
        MfaVerifyCommand.NotifyCanExecuteChanged();
    }

    public async Task LoadStaffAsync()
    {
        try
        {
            var list = await _api.GetStaffForLoginAsync();
            Staff.Clear();
            foreach (var person in list.Staff ?? Enumerable.Empty<UserDto>())
            {
                if (person is null || string.IsNullOrWhiteSpace(person.Id)) continue;
                Staff.Add(new StaffPickItem
                {
                    Id = person.Id,
                    Name = person.Name ?? "",
                    Role = person.Role ?? "",
                    HasPin = person.HasPin,
                });
            }
            StaffHint = Staff.Count == 0
                ? "No people yet. Finish owner setup first."
                : Staff.Any(s => s.HasPin)
                    ? "People without a PIN can still sign in with email."
                    : "Nobody has a PIN yet. Use email, then set a PIN in Settings.";
            var last = _settings.LastPinUserId;
            if (!string.IsNullOrWhiteSpace(last))
            {
                var match = Staff.FirstOrDefault(s => s.Id == last);
                if (match is not null) SelectStaff(match);
            }
        }
        catch (Exception ex)
        {
            StaffHint = ex.Message;
        }
    }

    public void SelectStaff(StaffPickItem item)
    {
        SelectedUserId = item.Id;
        SelectedStaffLabel = item.HasPin ? $"{item.Name} — enter PIN" : $"{item.Name} has no PIN. Switch to Email.";
        Error = item.HasPin ? null : "That person has not set a PIN. Use email sign-in, then set a PIN in Settings.";
        if (!item.HasPin)
        {
            UsePinMode = false;
            return;
        }
        UsePinMode = true;
        Pin = "";
        PinFocusRequested?.Invoke();
    }

    [RelayCommand]
    private void ShowPinMode()
    {
        UsePinMode = true;
        Error = null;
    }

    [RelayCommand]
    private void ShowEmailMode()
    {
        UsePinMode = false;
        Error = null;
    }

    [RelayCommand(CanExecute = nameof(CanAuthenticate))]
    private async Task LoginAsync()
    {
        if (Busy) return;
        Busy = true; Error = null;
        LoginCommand.NotifyCanExecuteChanged();
        PinLoginCommand.NotifyCanExecuteChanged();
        try
        {
            _settings.RememberEmail = RememberEmail;
            _settings.PreferPinLogin = false;
            var session = await _api.LoginAsync(Email.Trim(), Password);
            if (session.MfaRequired)
            {
                BeginMfaChallenge(session);
                return;
            }
            NavigateAfterLogin(session);
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            Password = "";
            try
            {
                var setup = await _api.GetSetupAsync();
                if (setup.Needed)
                {
                    HelpText = "This server still needs an owner account. Change server, then Use this PC or Connect so the setup wizard can open.";
                    if (App.MainWindowInstance is MainWindow mw)
                        mw.AppRootFrame.Navigate(typeof(SetupPage));
                }
                else
                    HelpText = "Check the email and password. On a single-PC install you can erase local accounts from the connect screen, or run: node scripts/reset-owner.mjs  New staff must be added in Settings → People.";
            }
            catch { /* keep prior help */ }
        }
        finally
        {
            Busy = false;
            LoginCommand.NotifyCanExecuteChanged();
            PinLoginCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanAuthenticate))]
    private async Task PinLoginAsync()
    {
        if (Busy) return;
        Busy = true; Error = null;
        LoginCommand.NotifyCanExecuteChanged();
        PinLoginCommand.NotifyCanExecuteChanged();
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedUserId))
                throw new InvalidOperationException("Tap your name first.");
            var session = await _api.PinLoginAsync(SelectedUserId, Pin);
            if (session.MfaRequired)
            {
                BeginMfaChallenge(session);
                return;
            }
            _settings.LastPinUserId = SelectedUserId;
            _settings.PreferPinLogin = true;
            NavigateAfterLogin(session);
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            Pin = "";
            PinFocusRequested?.Invoke();
        }
        finally
        {
            Busy = false;
            LoginCommand.NotifyCanExecuteChanged();
            PinLoginCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanAuthenticate() => !Busy && !MfaChallengeActive;

    // Method name MfaVerifyAsync => generated command MfaVerifyCommand (matches LoginPage XAML).
    [RelayCommand(CanExecute = nameof(CanVerifyMfa))]
    private async Task MfaVerifyAsync()
    {
        if (Busy || !MfaChallengeActive || string.IsNullOrWhiteSpace(_mfaChallengeToken)) return;
        Busy = true;
        Error = null;
        MfaVerifyCommand.NotifyCanExecuteChanged();
        LoginCommand.NotifyCanExecuteChanged();
        PinLoginCommand.NotifyCanExecuteChanged();
        try
        {
            var digits = new string(MfaCode.Where(char.IsDigit).ToArray());
            if (digits.Length < 6) throw new InvalidOperationException("Enter the 6-digit authenticator code.");
            var session = await _api.VerifyMfaLoginAsync(_mfaChallengeToken, digits);
            ClearMfaChallenge();
            if (_mfaPendingLogin?.User is not null && !string.IsNullOrWhiteSpace(SelectedUserId))
            {
                _settings.LastPinUserId = SelectedUserId;
                _settings.PreferPinLogin = UsePinMode;
            }
            NavigateAfterLogin(session);
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            MfaCode = "";
            MfaCodeFocusRequested?.Invoke();
        }
        finally
        {
            Busy = false;
            MfaVerifyCommand.NotifyCanExecuteChanged();
            LoginCommand.NotifyCanExecuteChanged();
            PinLoginCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanVerifyMfa() => !Busy && MfaChallengeActive && MfaCode.Length >= 6;

    partial void OnMfaCodeChanged(string value)
    {
        MfaVerifyCommand.NotifyCanExecuteChanged();
        if (!Busy && MfaChallengeActive && value.Length >= 6 && MfaVerifyCommand.CanExecute(null))
            _ = MfaVerifyCommand.ExecuteAsync(null);
    }

    [RelayCommand]
    private void CancelMfaChallenge()
    {
        ClearMfaChallenge();
        Error = null;
        LoginCommand.NotifyCanExecuteChanged();
        PinLoginCommand.NotifyCanExecuteChanged();
    }

    private static void NavigateAfterLogin(LoginResponseDto session)
    {
        if (App.MainWindowInstance is not MainWindow w) return;
        if (session.User is null)
            throw new InvalidOperationException("Sign-in succeeded but the server returned no user.");
        var needsSetup = session.RequiresSetup || session.User.MustChangePassword;
        w.AppRootFrame.Navigate(needsSetup ? typeof(AccountSetupPage) : typeof(ShellPage));
    }

    [RelayCommand]
    private void ChangeServer()
    {
        _settings.ClearConnection();
        if (App.MainWindowInstance is MainWindow w) w.AppRootFrame.Navigate(typeof(ServerConnectPage));
    }
}

public partial class AccountSetupViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly AuthSession _session;

    public AccountSetupViewModel(ApiClient api, AuthSession session)
    {
        _api = api;
        _session = session;
        Greeting = string.IsNullOrWhiteSpace(session.User?.Name)
            ? "Choose a new password before you continue."
            : $"Welcome, {session.User!.Name}. Choose a new password before you continue.";
    }

    [ObservableProperty] private string greeting = "";
    [ObservableProperty] private string newPassword = "";
    [ObservableProperty] private string confirmPassword = "";
    [ObservableProperty] private string newPin = "";
    [ObservableProperty] private string confirmPin = "";
    [ObservableProperty] private string? error;
    [ObservableProperty] private bool busy;

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task CompleteAsync()
    {
        if (Busy) return;
        Busy = true;
        Error = null;
        CompleteCommand.NotifyCanExecuteChanged();
        try
        {
            if (NewPassword.Length < 10)
                throw new InvalidOperationException("Use at least 10 characters for the new password.");
            if (NewPassword != ConfirmPassword)
                throw new InvalidOperationException("New password and confirmation do not match.");

            string? pin = null;
            if (!string.IsNullOrWhiteSpace(NewPin) || !string.IsNullOrWhiteSpace(ConfirmPin))
            {
                var digits = new string(NewPin.Where(char.IsDigit).ToArray());
                if (digits.Length is < 4 or > 6)
                    throw new InvalidOperationException("PIN must be 4–6 digits, or leave both PIN fields blank.");
                if (NewPin != ConfirmPin)
                    throw new InvalidOperationException("PIN and confirmation do not match.");
                pin = digits;
            }

            await _api.CompleteSetupAsync(NewPassword, ConfirmPassword, pin);
            if (_session.User is not null)
                _session.User.MustChangePassword = false;
            if (App.MainWindowInstance is MainWindow w)
                w.AppRootFrame.Navigate(typeof(ShellPage));
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
        finally
        {
            Busy = false;
            CompleteCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanSubmit() => !Busy;
}

public partial class EmployeeRow : ObservableObject
{
    public string Id { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Username { get; set; }
    public string Role { get; set; } = "";
    public string AccountStatus { get; set; } = "active";
    public bool Active { get; set; }
    public bool MustChangePassword { get; set; }
    public bool HasPin { get; set; }
    public string? EmployeeNumber { get; set; }

    public string MetaLine
    {
        get
        {
            var user = string.IsNullOrWhiteSpace(Username) ? "no username" : Username!;
            var pin = HasPin ? "PIN on" : "no PIN";
            var setup = MustChangePassword ? " · needs setup" : "";
            var number = string.IsNullOrWhiteSpace(EmployeeNumber) ? "" : $" · {EmployeeNumber}";
            return $"{Email} · {user} · {Role} · {StatusLabel} · {pin}{setup}{number}";
        }
    }

    public string StatusLabel => Active && AccountStatus == "active" ? "active" : AccountStatus;
    public Visibility DeactivateVisibility => Active ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ReactivateVisibility => Active ? Visibility.Collapsed : Visibility.Visible;
}

public partial class EmployeesViewModel : ObservableObject
{
    private readonly ApiClient _api;

    public EmployeesViewModel(ApiClient api) => _api = api;

    public ObservableCollection<EmployeeRow> Employees { get; } = new();

    [ObservableProperty] private string firstName = "";
    [ObservableProperty] private string lastName = "";
    [ObservableProperty] private string email = "";
    [ObservableProperty] private string username = "";
    [ObservableProperty] private int roleIndex;
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;
    [ObservableProperty] private bool busy;

    public string RoleForIndex(int index) => index switch
    {
        1 => "technician",
        2 => "admin",
        3 => "manager",
        4 => "inventory",
        5 => "accounts",
        6 => "trainee",
        _ => "counter",
    };

    [RelayCommand]
    private async Task LoadAsync()
    {
        Error = null;
        try
        {
            var list = await _api.GetEmployeesV3Async();
            Employees.Clear();
            foreach (var row in list.Employees)
            {
                Employees.Add(new EmployeeRow
                {
                    Id = row.Id,
                    DisplayName = string.IsNullOrWhiteSpace(row.DisplayName) ? row.Name : row.DisplayName,
                    Email = row.Email,
                    Username = row.Username,
                    Role = row.Role,
                    AccountStatus = row.AccountStatus,
                    Active = row.Active,
                    MustChangePassword = row.MustChangePassword,
                    HasPin = row.HasPin,
                    EmployeeNumber = row.EmployeeNumber,
                });
            }
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
    }

    public async Task<string?> CreateEmployeeAsync()
    {
        if (Busy) return null;
        Busy = true;
        Info = null;
        Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(FirstName) || string.IsNullOrWhiteSpace(LastName))
                throw new InvalidOperationException("Enter first and last name.");
            if (string.IsNullOrWhiteSpace(Email) || !Email.Contains('@'))
                throw new InvalidOperationException("Enter a valid email.");

            var created = await _api.CreateEmployeeV3Async(
                FirstName.Trim(),
                LastName.Trim(),
                Email.Trim(),
                RoleForIndex(RoleIndex),
                string.IsNullOrWhiteSpace(Username) ? null : Username.Trim());

            FirstName = LastName = Email = Username = "";
            RoleIndex = 0;
            Info = "Employee created. Share the temporary password once — it will not be shown again.";
            await LoadAsync();
            return created.TemporaryPassword;
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            return null;
        }
        finally
        {
            Busy = false;
        }
    }

    public async Task<string?> ResetPasswordAsync(EmployeeRow? employee)
    {
        if (employee is null || Busy) return null;
        Busy = true;
        Info = null;
        Error = null;
        try
        {
            var reset = await _api.ResetEmployeePasswordV3Async(employee.Id);
            Info = $"Temporary password issued for {employee.DisplayName}. Share it once.";
            await LoadAsync();
            return reset.TemporaryPassword;
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            return null;
        }
        finally
        {
            Busy = false;
        }
    }

    public async Task DeactivateAsync(EmployeeRow? employee)
    {
        if (employee is null || Busy) return;
        Busy = true;
        Info = null;
        Error = null;
        try
        {
            await _api.DeactivateEmployeeV3Async(employee.Id);
            Info = $"{employee.DisplayName} deactivated.";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
        finally
        {
            Busy = false;
        }
    }

    public async Task ReactivateAsync(EmployeeRow? employee)
    {
        if (employee is null || Busy) return;
        Busy = true;
        Info = null;
        Error = null;
        try
        {
            await _api.ReactivateEmployeeV3Async(employee.Id);
            Info = $"{employee.DisplayName} reactivated.";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
        finally
        {
            Busy = false;
        }
    }
}

public partial class ShellViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly AuthSession _session;
    private readonly IAppSettingsStore _settings;
    private readonly NotificationCenter _notifications;
    private readonly TrayIconService _tray;
    private readonly PrintQueueWorker _printQueue;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private bool _started;
    private int _lastReadyCount = -1;
    private int _lastWalkInCount = -1;

    public ShellViewModel(ApiClient api, AuthSession session, IAppSettingsStore settings, NotificationCenter notifications, TrayIconService tray, PrintQueueWorker printQueue)
    {
        _api = api;
        _session = session;
        _settings = settings;
        _notifications = notifications;
        _tray = tray;
        _printQueue = printQueue;
        UserDisplay = session.User is null ? "" : $"{session.User.Name} · {session.User.Role}";
        BrandTitle = ClientBrand.AppName;
        var shop = _settings.LastShopName;
        BusinessName = string.IsNullOrWhiteSpace(shop) || shop == "TechBench NQ" ? ClientBrand.BusinessName : shop;
        _api.Changed += RefreshBanner;
        _notifications.Changed += RefreshUnread;
        _notifications.Raised += item => LiveToast?.Invoke(item);
        _notifications.SetViewerRole(session.User?.Role);
        RefreshBanner();
        RefreshUnread();
    }

    public ObservableCollection<AppNotificationItem> Notifications => _notifications.Items;
    public event Action<AppNotificationItem>? LiveToast;

    [ObservableProperty] private string brandTitle = "";
    [ObservableProperty] private string businessName = "";
    [ObservableProperty] private string userDisplay = "";
    [ObservableProperty] private string searchQuery = "";
    [ObservableProperty] private bool isBannerOpen;
    [ObservableProperty] private string bannerTitle = "";
    [ObservableProperty] private string bannerMessage = "";
    [ObservableProperty] private string unreadText = "";
    [ObservableProperty] private Visibility badgeVisibility = Visibility.Collapsed;
    [ObservableProperty] private string whosNextText = "Who’s next: loading…";
    [ObservableProperty] private string healthText = "";
    [ObservableProperty] private string? readyJobId;
    [ObservableProperty] private string? walkInId;
    [ObservableProperty] private string breadcrumbSection = "Main workspace";
    [ObservableProperty] private string breadcrumbPage = "Dashboard";
    [ObservableProperty] private string? breadcrumbDetail;
    [ObservableProperty] private string? currentNavTag = "dashboard";
    [ObservableProperty] private bool isCurrentNavPinned;
    [ObservableProperty] private Visibility pinNavVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility openTabsVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility pinnedNavVisibility = Visibility.Collapsed;

    public ObservableCollection<ShellOpenRecordItem> OpenTabs { get; } = new();
    public ObservableCollection<ShellPinnedNavItem> PinnedNavItems { get; } = new();
    public BusinessModulesDto BusinessModules { get; private set; } = new();
    public event Action? NavigationModulesChanged;

    public string BreadcrumbText
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(BreadcrumbDetail))
                return $"{BreadcrumbSection} › {BreadcrumbPage} › {BreadcrumbDetail}";
            return $"{BreadcrumbSection} › {BreadcrumbPage}";
        }
    }

    public string UserRole => _session.User?.Role ?? "";

    public void LoadChromeState()
    {
        RefreshPinnedNav();
        OpenTabs.Clear();
        foreach (var tab in _settings.PersistedOpenRecords)
            OpenTabs.Add(tab);
        OpenTabsVisibility = OpenTabs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public void SetBreadcrumbForTag(string? tag)
    {
        CurrentNavTag = tag;
        var (section, page) = ShellNavigation.BreadcrumbForTag(tag);
        BreadcrumbSection = section;
        BreadcrumbPage = page;
        BreadcrumbDetail = null;
        RefreshPinChrome();
        OnPropertyChanged(nameof(BreadcrumbText));
    }

    public void SetBreadcrumbForPage(Type pageType, object? param = null)
    {
        var (section, page, detail) = ShellNavigation.BreadcrumbForPage(pageType, param);
        BreadcrumbSection = section;
        BreadcrumbPage = page;
        BreadcrumbDetail = detail;
        CurrentNavTag = null;
        RefreshPinChrome();
        OnPropertyChanged(nameof(BreadcrumbText));
    }

    private void RefreshPinChrome()
    {
        var canPin = !string.IsNullOrWhiteSpace(CurrentNavTag);
        PinNavVisibility = canPin ? Visibility.Visible : Visibility.Collapsed;
        IsCurrentNavPinned = canPin && _settings.IsNavPinned(CurrentNavTag!);
    }

    public void TogglePinCurrentNav()
    {
        if (string.IsNullOrWhiteSpace(CurrentNavTag)) return;
        var label = ShellNavigation.LabelForPinTag(CurrentNavTag);
        _settings.TogglePinnedNav(CurrentNavTag, label);
        RefreshPinnedNav();
        RefreshPinChrome();
    }

    public void RefreshPinnedNav()
    {
        PinnedNavItems.Clear();
        foreach (var p in _settings.PinnedNav)
            PinnedNavItems.Add(p);
        PinnedNavVisibility = PinnedNavItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public void PushOpenRecord(ShellOpenRecordKind kind, string id, string title)
    {
        id = (id ?? "").Trim();
        title = string.IsNullOrWhiteSpace(title) ? id : title.Trim();
        if (string.IsNullOrWhiteSpace(id)) return;

        var item = new ShellOpenRecordItem { Kind = kind, Id = id, Title = title };
        for (var i = OpenTabs.Count - 1; i >= 0; i--)
        {
            if (string.Equals(OpenTabs[i].Key, item.Key, StringComparison.OrdinalIgnoreCase))
                OpenTabs.RemoveAt(i);
        }
        OpenTabs.Insert(0, item);
        while (OpenTabs.Count > 8)
            OpenTabs.RemoveAt(OpenTabs.Count - 1);
        OpenTabsVisibility = OpenTabs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _settings.SaveOpenRecords(OpenTabs);
    }

    public void RemoveOpenRecord(ShellOpenRecordItem item)
    {
        for (var i = OpenTabs.Count - 1; i >= 0; i--)
        {
            if (string.Equals(OpenTabs[i].Key, item.Key, StringComparison.OrdinalIgnoreCase))
                OpenTabs.RemoveAt(i);
        }
        OpenTabsVisibility = OpenTabs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _settings.SaveOpenRecords(OpenTabs);
    }

    public bool CanQuickCreate(string action) => ShellNavigation.CanQuickCreate(UserRole, action);

    public async Task RefreshBusinessModulesAsync()
    {
        try
        {
            var mode = await _api.GetBusinessModeAsync();
            BusinessModules = mode.Modules ?? new BusinessModulesDto();
            NavigationModulesChanged?.Invoke();
        }
        catch
        {
            /* keep defaults */
        }
    }

    public async Task StartAsync()
    {
        if (_started) return;
        _started = true;
        try
        {
            LoadChromeState();
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "ShellViewModel.LoadChromeState");
        }
        await RefreshBusinessModulesAsync();
        WindowsNotify.EnsureIdentity();
        try
        {
            if (App.MainWindowInstance is MainWindow window)
            {
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
                _tray.Attach(hwnd);
            }
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "ShellViewModel.TrayAttach");
        }
        _timer.Tick += async (_, _) =>
        {
            try { await PollAsync(); }
            catch (Exception ex) { CrashLog.Write(ex, "ShellViewModel.PollAsync"); }
        };
        _timer.Start();
        await PollAsync();
    }

    public void Stop()
    {
        _timer.Stop();
        _tray.Dispose();
    }

    private async Task PollAsync()
    {
        var up = await _api.PingAsync();
        if (up) await _api.FlushOfflineAsync();
        RefreshBanner();
        if (!up)
        {
            _notifications.IngestInbox(new InboxSnapshotDto(), false);
            _tray.UpdateTip("Workshop OS · offline");
            return;
        }
        try
        {
            var inbox = await _api.GetInboxAsync();
            _notifications.IngestInbox(inbox, true);
            var notes = await _api.GetNotificationsAsync(_notifications.Since);
            _notifications.IngestServer(notes.Notifications);
            _tray.UpdateTip($"Workshop OS · {inbox.ReadyCount} ready · {inbox.LowStockCount} low · {inbox.WalkInCount} waiting");
            if (inbox.ReadyCount > _lastReadyCount && _lastReadyCount >= 0)
            {
                _tray.Balloon("Ready for pickup", $"{inbox.ReadyCount} job(s) waiting at the counter");
                SoundCues.Ready();
            }
            if (inbox.WalkInCount > _lastWalkInCount && _lastWalkInCount >= 0)
                SoundCues.WalkIn();
            _lastReadyCount = inbox.ReadyCount;
            _lastWalkInCount = inbox.WalkInCount;

            var next = await _api.GetWhosNextAsync();
            ReadyJobId = next.Ready?.Id;
            WalkInId = next.WalkIn?.Id;
            var readyBit = next.Ready is null ? "No ready jobs" : $"Ready {next.Ready.Number} · {next.Ready.CustomerName}";
            var walkBit = next.WalkIn is null ? "No walk-ins" : $"Walk-in {next.WalkIn.Name}";
            var briefTip = "";
            try
            {
                var brief = await _api.GetExperienceBriefAsync();
                briefTip = string.IsNullOrWhiteSpace(brief.Tip) ? "" : $"  ·  {brief.Tip}";
            }
            catch { /* optional */ }
            WhosNextText = $"Who’s next: {walkBit}  ·  {readyBit}{briefTip}";

            var health = await _api.GetHealthDetailAsync();
            var backup = health.BackupStale ? "Backup stale" : $"Backup {health.LastBackupAgeHours ?? 0}h";
            HealthText = $"{health.SquareMode} · {health.SmsStatus} · {backup} · print {health.PrintQueueDepth}";
            if (health.BackupStale)
                _notifications.Raise("Backup overdue", "Run an owner backup or failover export.", "health", null, "health:backup", toastOs: true);

            var drift = await _api.GetCashDriftAsync();
            if (!string.IsNullOrWhiteSpace(drift.Alert))
            {
                _notifications.Raise("Cash drift", drift.Alert!, "money", null, $"drift:{DateTime.UtcNow:yyyyMMdd}", toastOs: true);
                SoundCues.Alert();
            }

            await _printQueue.TickAsync();
        }
        catch
        {
            /* keep last known */
        }
        RefreshUnread();
    }

    public async Task<List<JobRowDto>> FindJobsAsync(string q)
    {
        var result = await _api.GetJobsAsync(q);
        return result.Jobs ?? new List<JobRowDto>();
    }

    public void RefreshUnread()
    {
        var count = _notifications.UnreadCount;
        UnreadText = count > 9 ? "9+" : count.ToString();
        BadgeVisibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public async Task MarkAllReadAsync()
    {
        _notifications.MarkAllRead();
        RefreshUnread();
        if (!_api.IsOnline) return;
        try
        {
            await _api.MarkAllNotificationsReadAsync();
        }
        catch
        {
            /* local read state already updated */
        }
    }

    public async Task MarkReadAsync(AppNotificationItem item)
    {
        _notifications.MarkRead(item);
        RefreshUnread();
        if (string.IsNullOrWhiteSpace(item.ServerId) || !_api.IsOnline) return;
        try
        {
            await _api.MarkNotificationReadAsync(item.ServerId);
        }
        catch
        {
            /* keep local read */
        }
    }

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

    public async Task<List<StaffPickItem>> LoadLockStaffAsync()
    {
        var staff = await _api.GetStaffForLoginAsync();
        return staff.Staff
            .Where(s => s.HasPin)
            .Select(s => new StaffPickItem { Id = s.Id, Name = s.Name, HasPin = true })
            .ToList();
    }

    public async Task UnlockWithPinAsync(string userId, string pin)
    {
        var digits = new string((pin ?? "").Where(char.IsDigit).ToArray());
        if (digits.Length < 4) throw new InvalidOperationException("Enter a 4–6 digit PIN.");
        var session = await _api.PinLoginAsync(userId, digits);
        if (session.MfaRequired)
            throw new InvalidOperationException("MFA is required. Sign out and sign in with your authenticator code.");
        UserDisplay = _session.User is null ? "" : $"{_session.User.Name} · {_session.User.Role}";
        LoadChromeState();
    }

    [RelayCommand]
    private async Task LogoutAsync()
    {
        Stop();
        await _api.LogoutAsync();
        if (App.MainWindowInstance is MainWindow w) w.AppRootFrame.Navigate(typeof(LoginPage));
    }
}

public partial class JobsViewModel : ObservableObject
{
    private readonly ApiClient _api;
    public JobsViewModel(ApiClient api) => _api = api;

    public ObservableCollection<JobRowDto> Jobs { get; } = new();
    public ObservableCollection<BoardColumnDto> Columns { get; } = new();

    [ObservableProperty] private string query = "";
    [ObservableProperty] private string filter = "";
    [ObservableProperty] private string? error;
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? statusSummary;
    [ObservableProperty] private bool busy;
    [ObservableProperty] private bool isBoardView = true;
    [ObservableProperty] private Visibility boardVisibility = Visibility.Visible;
    [ObservableProperty] private Visibility tableVisibility = Visibility.Collapsed;
    [ObservableProperty] private string boardModeLabel = "Board";
    [ObservableProperty] private string tableModeLabel = "Table";

    partial void OnIsBoardViewChanged(bool value)
    {
        BoardVisibility = value ? Visibility.Visible : Visibility.Collapsed;
        TableVisibility = value ? Visibility.Collapsed : Visibility.Visible;
    }

    [RelayCommand]
    private void ShowBoard() => IsBoardView = true;

    [RelayCommand]
    private void ShowTable() => IsBoardView = false;

    [RelayCommand]
    private async Task LoadAsync()
    {
        Busy = true; Error = null;
        try
        {
            var openTask = _api.GetJobsAsync(
                string.IsNullOrWhiteSpace(Query) ? null : Query,
                string.IsNullOrWhiteSpace(Filter) ? null : Filter);

            // Completed column needs an explicit filter — default /api/jobs excludes collected.
            Task<JobsResponseDto>? completedTask = null;
            Task<AgendaDto>? agendaTask = null;
            if (IsBoardView && string.IsNullOrWhiteSpace(Filter))
            {
                completedTask = _api.GetJobsAsync(string.IsNullOrWhiteSpace(Query) ? null : Query, "collected");
                agendaTask = _api.GetAgendaAsync();
            }

            var result = await openTask;
            Jobs.Clear();
            foreach (var job in result.Jobs) Jobs.Add(job);

            // Cap Completed so a long history does not dominate the board.
            var completed = completedTask is null
                ? new List<JobRowDto>()
                : (await completedTask).Jobs.Take(40).ToList();
            var appointments = agendaTask is null
                ? new List<AppointmentDto>()
                : (await agendaTask).Appointments
                    .Where(a => a.Status is not ("cancelled" or "converted"))
                    .ToList();

            RebuildBoard(result.Jobs, completed, appointments);

            var boardCount = Columns.Sum(c => c.Cards.Count);
            var urgent = result.Jobs.Count(j => j.Priority is "urgent" or "same_day");
            var overdue = result.Jobs.Count(j => j.Overdue);
            StatusSummary = IsBoardView
                ? $"{boardCount} on board · moves use allowed transitions only"
                : $"{result.Jobs.Count} ticket{(result.Jobs.Count == 1 ? "" : "s")}"
                    + (urgent > 0 ? $" · {urgent} urgent" : "")
                    + (overdue > 0 ? $" · {overdue} overdue" : "");
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { Busy = false; }
    }

    private void RebuildBoard(IReadOnlyList<JobRowDto> openJobs, IReadOnlyList<JobRowDto> completedJobs, IReadOnlyList<AppointmentDto> appointments)
    {
        Columns.Clear();
        var byStatus = openJobs
            .Concat(completedJobs.Where(c => openJobs.All(o => o.Id != c.Id)))
            .GroupBy(j => j.Status, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        foreach (var (key, title, status) in TicketLabels.BoardColumns)
        {
            var column = new BoardColumnDto
            {
                Key = key,
                Title = title,
                Status = status,
                GateHint = status is null ? "Today’s appointments — check in to create a ticket." : TicketLabels.BoardGateHint(status),
            };

            if (status is null)
            {
                foreach (var appt in appointments.OrderBy(a => a.StartsAt))
                {
                    column.Cards.Add(new BoardCardDto
                    {
                        Kind = "appointment",
                        Id = appt.Id,
                        Title = string.IsNullOrWhiteSpace(appt.Device) ? appt.CustomerName : appt.Device,
                        Subtitle = appt.CustomerName,
                        Meta = $"{FormatApptWhen(appt.StartsAt)} · {appt.Fault}",
                        GateHint = null,
                    });
                }
            }
            else if (byStatus.TryGetValue(status, out var jobs))
            {
                foreach (var job in jobs)
                    column.Cards.Add(ToBoardCard(job));
            }

            Columns.Add(column);
        }
    }

    private static BoardCardDto ToBoardCard(JobRowDto job)
    {
        var moves = TicketLabels.AllowedManualStatuses(job.Status)
            .Where(s => s != "cancelled")
            .Select(s => new BoardMoveDto
            {
                JobId = job.Id,
                Status = s,
                Label = $"→ {TicketLabels.BoardColumnTitle(s)}",
            })
            .ToList();

        var bits = new List<string>();
        if (!string.IsNullOrWhiteSpace(job.CustomerName)) bits.Add(job.CustomerName!);
        if (!string.IsNullOrWhiteSpace(job.Tray)) bits.Add($"Tray {job.Tray}");
        if (!string.IsNullOrWhiteSpace(job.PromisedOn)) bits.Add($"Due {job.PromisedOn}");
        if (job.BalanceCents is > 0) bits.Add($"Bal {Money.Aud(job.BalanceCents.Value)}");
        if (!string.IsNullOrWhiteSpace(job.NextAction)) bits.Add(job.NextAction!);

        var device = $"{(string.IsNullOrWhiteSpace(job.Brand) ? "" : job.Brand + " ")}{job.Model}".Trim();
        return new BoardCardDto
        {
            Kind = "job",
            Id = job.Id,
            Title = string.IsNullOrWhiteSpace(device) ? job.Number : device,
            Subtitle = job.Number + (job.Priority is "urgent" or "same_day" ? $" · {TicketLabels.Priority(job.Priority)}" : ""),
            Meta = string.Join(" · ", bits),
            Status = job.Status,
            IsUrgent = job.Priority is "urgent" or "same_day",
            IsOverdue = job.Overdue,
            GateHint = TicketLabels.BoardGateHint(job.Status),
            Moves = moves,
        };
    }

    private static string FormatApptWhen(string startsAt)
    {
        if (string.IsNullOrWhiteSpace(startsAt)) return "—";
        var text = startsAt.Replace('T', ' ');
        return text.Length >= 16 ? text[..16] : text;
    }

    [RelayCommand]
    private async Task MoveJobAsync(BoardMoveDto? move)
    {
        if (move is null || string.IsNullOrWhiteSpace(move.JobId) || string.IsNullOrWhiteSpace(move.Status)) return;
        Info = null; Error = null;
        try
        {
            // Server enforces JOB_STATUS_TRANSITIONS and blocks ready/collected on this route.
            await _api.ChangeJobStatusAsync(move.JobId, move.Status);
            Info = $"Moved to {TicketLabels.Status(move.Status)}.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task CheckInAppointmentAsync(BoardCardDto? card)
    {
        if (card is null || !card.IsAppointment) return;
        Info = null; Error = null;
        try
        {
            await _api.ConvertAppointmentAsync(card.Id);
            Info = "Appointment checked in — ticket is on Received.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}

public partial class NewJobViewModel : ObservableObject
{
    private const int StepCount = 7;
    private readonly ApiClient _api;
    private DeviceCatalogDto? _catalog;
    private readonly Dictionary<string, List<string>> _modelsByBrand = new(StringComparer.OrdinalIgnoreCase);
    private long _diagnosticFeeCents = 3000;

    public NewJobViewModel(ApiClient api)
    {
        _api = api;
        RefreshStepCopy();
    }

    public Action<string>? Created { get; set; }
    public ObservableCollection<string> FaultChips { get; } = new();
    public ObservableCollection<ExpressLaneDto> ExpressLanes { get; } = new();
    public ObservableCollection<string> ReferralSources { get; } = new();
    public ObservableCollection<ShopSiteDto> Shops { get; } = new();
    public ObservableCollection<CustomerDto> CustomerMatches { get; } = new();
    public ObservableCollection<string> Brands { get; } = new();
    public ObservableCollection<string> Models { get; } = new();
    public ObservableCollection<IntakeTestItem> IntakeTests { get; } = new();
    public ObservableCollection<PhotoSlotItem> PhotoSlots { get; } = new();
    public ObservableCollection<string> GuideLines { get; } = new();
    public ObservableCollection<QuoteTemplateDto> QuoteTemplates { get; } = new();

    [ObservableProperty] private int step = 1;
    [ObservableProperty] private string stepTitle = "";
    [ObservableProperty] private string stepSubtitle = "";
    [ObservableProperty] private string nextLabel = "Continue";
    [ObservableProperty] private string backLabel = "Back";
    [ObservableProperty] private string stepProgressLabel = "Step 1 of 7 · Customer";
    [ObservableProperty] private string scanRaw = "";
    [ObservableProperty] private string customerName = "";
    [ObservableProperty] private string customerPhone = "";
    [ObservableProperty] private string customerEmail = "";
    [ObservableProperty] private string? selectedCustomerId;
    [ObservableProperty] private string customerHint = "New customer will be created on check-in.";
    [ObservableProperty] private string deviceType = "phone";
    [ObservableProperty] private string? selectedBrand = "Apple";
    [ObservableProperty] private string? selectedModel;
    [ObservableProperty] private string customModel = "";
    [ObservableProperty] private string make = "Apple";
    [ObservableProperty] private string model = "";
    [ObservableProperty] private string imei = "";
    [ObservableProperty] private string serialNumber = "";
    [ObservableProperty] private string fault = "";
    [ObservableProperty] private string damage = "";
    [ObservableProperty] private string accessories = "";
    [ObservableProperty] private string promisedOn = "";
    [ObservableProperty] private string intakeMode = "assessment";
    [ObservableProperty] private string priority = "normal";
    [ObservableProperty] private string? promiseWarning;
    [ObservableProperty] private string imeiLookupHint = "Lookup uses the IMEI API key from Settings → Integrations.";
    [ObservableProperty] private string photoSummary = "Photos are optional for standard phone repairs — attach if useful for disputes.";
    [ObservableProperty] private string guideHint = "";
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;
    [ObservableProperty] private bool busy;
    [ObservableProperty] private bool printLabelAfter = true;
    [ObservableProperty] private bool deliverTermsAfter = true;
    [ObservableProperty] private bool sendCheckInSms = true;
    [ObservableProperty] private bool collectDiagnosticAfter;
    [ObservableProperty] private bool createSigningLinkAfter;
    [ObservableProperty] private string? selectedExpressLaneId;
    [ObservableProperty] private string? selectedLeadSource;
    [ObservableProperty] private string? selectedShopId;
    [ObservableProperty] private QuoteTemplateDto? selectedQuoteTemplate;
    [ObservableProperty] private string expressHint = "Tap Screen / Battery / Liquid to pre-fill fault and focused tests.";
    [ObservableProperty] private string powersOn = "yes";
    [ObservableProperty] private string unableToTestReason = "";
    [ObservableProperty] private string accessInstructions = "";
    [ObservableProperty] private bool noticesAcknowledged;
    [ObservableProperty] private string noticesPreview = "Notices load after catalog…";
    [ObservableProperty] private bool linkFamilyVisit;
    [ObservableProperty] private string familyVisitLabel = "";
    [ObservableProperty] private string? existingFamilyVisitId;
    [ObservableProperty] private string diagnosticFeeHint = "Diagnostic fee loads from Settings → Pricing.";
    [ObservableProperty] private string quoteStepHint = "Pick a template when the fault matches, or leave blank for assessment-first.";
    [ObservableProperty] private string reviewSummary = "";
    public ObservableCollection<IntakeNoticeDto> IntakeNotices { get; } = new();

    public Visibility Step1Visibility => Step == 1 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility Step2Visibility => Step == 2 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility Step3Visibility => Step == 3 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility Step4Visibility => Step == 4 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility Step5Visibility => Step == 5 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility Step6Visibility => Step == 6 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility Step7Visibility => Step == 7 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility BackVisibility => Step > 1 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility NextVisibility => Step < StepCount ? Visibility.Visible : Visibility.Collapsed;
    public Visibility CreateVisibility => Step == StepCount ? Visibility.Visible : Visibility.Collapsed;

    partial void OnStepChanged(int value)
    {
        RefreshStepCopy();
        if (value == 5) _ = RefreshQuoteStepAsync();
        if (value == StepCount) RefreshReviewSummary();
        OnPropertyChanged(nameof(Step1Visibility));
        OnPropertyChanged(nameof(Step2Visibility));
        OnPropertyChanged(nameof(Step3Visibility));
        OnPropertyChanged(nameof(Step4Visibility));
        OnPropertyChanged(nameof(Step5Visibility));
        OnPropertyChanged(nameof(Step6Visibility));
        OnPropertyChanged(nameof(Step7Visibility));
        OnPropertyChanged(nameof(BackVisibility));
        OnPropertyChanged(nameof(NextVisibility));
        OnPropertyChanged(nameof(CreateVisibility));
    }

    private void RefreshStepCopy()
    {
        (StepTitle, StepSubtitle, NextLabel, StepProgressLabel) = Step switch
        {
            1 => ("Customer", "Find a returning customer or book a new one. Scan is optional.", "Continue to device", "Step 1 of 7 · Customer"),
            2 => ("Device", "Brand and model are enough for a standard phone repair. IMEI and serial help later.", "Continue to fault", "Step 2 of 7 · Device"),
            3 => ("Fault", "What is wrong, intake mode, and when it is promised.", "Continue to condition", "Step 3 of 7 · Fault"),
            4 => ("Condition", "Optional damage notes, accessories, photos, and quick function checks.", "Continue to quote", "Step 4 of 7 · Condition"),
            5 => ("Quote & diagnostic fee", "Guide price and shop diagnostic fee from settings — no invented amounts.", "Continue to terms", "Step 5 of 7 · Quote"),
            6 => ("Terms & signature", "Show written notices. Signature link can be opened after the ticket is created.", "Review & create", "Step 6 of 7 · Terms"),
            _ => ("Create ticket", "Confirm the booking, print the Brother label, then open the ticket.", "Create ticket", "Step 7 of 7 · Create"),
        };
    }

    [RelayCommand]
    private async Task LoadCatalogAsync()
    {
        try
        {
            _catalog = await _api.GetDeviceCatalogAsync();
            Brands.Clear();
            _modelsByBrand.Clear();
            foreach (var brand in _catalog.Brands)
            {
                Brands.Add(brand.Name);
                _modelsByBrand[brand.Name] = brand.Models.ToList();
            }
            IntakeTests.Clear();
            foreach (var test in _catalog.IntakeTests)
                IntakeTests.Add(new IntakeTestItem { Id = test.Id, Label = test.Label });
            PhotoSlots.Clear();
            foreach (var photo in _catalog.PhotoRequirements)
                PhotoSlots.Add(new PhotoSlotItem { Kind = photo.Kind, Label = photo.Label, Required = photo.Required });
            GuideLines.Clear();
            foreach (var g in _catalog.RepairGuideAud)
                GuideLines.Add(g.DisplayLine);
            GuideHint = string.Join(" · ", _catalog.RepairGuideAud.Take(3).Select(g => $"{g.Fault} A${g.LabourFrom}–{g.LabourTo}"));
            if (string.IsNullOrWhiteSpace(SelectedBrand) && Brands.Count > 0) SelectedBrand = Brands[0];
            RefreshModelsForBrand();
            SoftenPhonePhotoRequirements();
            RefreshPhotoSummary();
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            if (Brands.Count == 0)
            {
                Brands.Add("Apple"); Brands.Add("Samsung"); Brands.Add("Google"); Brands.Add("Other");
                _modelsByBrand["Apple"] = new List<string> { "iPhone 15", "iPhone 14", "iPhone 13", "Other Apple iPhone" };
                _modelsByBrand["Samsung"] = new List<string> { "Galaxy S24", "Galaxy A55", "Other Samsung phone" };
                _modelsByBrand["Google"] = new List<string> { "Pixel 9", "Pixel 8", "Other Google Pixel" };
                _modelsByBrand["Other"] = new List<string> { "Other / unknown model" };
                SelectedBrand = "Apple";
                RefreshModelsForBrand();
            }
            if (IntakeTests.Count == 0)
            {
                foreach (var label in new[] { "Powers on", "Display", "Touch", "Cameras", "Mic / speaker", "Charges", "Buttons" })
                    IntakeTests.Add(new IntakeTestItem { Id = label, Label = label });
            }
            if (PhotoSlots.Count == 0)
            {
                PhotoSlots.Add(new PhotoSlotItem { Kind = "front", Label = "Front of device", Required = false });
                PhotoSlots.Add(new PhotoSlotItem { Kind = "back", Label = "Back of device", Required = false });
                PhotoSlots.Add(new PhotoSlotItem { Kind = "damage", Label = "Damage close-up", Required = false });
            }
        }
        await LoadBenchPackAsync();
        await LoadIntakeNoticesAsync();
        await LoadDiagnosticFeeAsync();
    }

    private void SoftenPhonePhotoRequirements()
    {
        var phone = string.Equals(DeviceType, "phone", StringComparison.OrdinalIgnoreCase);
        foreach (var slot in PhotoSlots)
        {
            if (phone)
            {
                slot.Required = false;
                continue;
            }
            var catalogRequired = _catalog?.PhotoRequirements.FirstOrDefault(p =>
                string.Equals(p.Kind, slot.Kind, StringComparison.OrdinalIgnoreCase))?.Required;
            slot.Required = catalogRequired ?? slot.Required;
        }
    }

    private async Task LoadDiagnosticFeeAsync()
    {
        try
        {
            var settings = await _api.GetSettingsAsync();
            if (settings.Diagnostic?.FeeCents > 0)
                _diagnosticFeeCents = settings.Diagnostic.FeeCents;
            var policy = settings.Diagnostic?.Policy switch
            {
                "keep_separate" => "kept separate from the repair",
                _ => "applied toward an approved repair",
            };
            DiagnosticFeeHint = $"Shop diagnostic fee {Money.Aud(_diagnosticFeeCents)} · {policy}.";
        }
        catch
        {
            DiagnosticFeeHint = $"Could not load Settings → Pricing; using last known fee {Money.Aud(_diagnosticFeeCents)}.";
        }
    }

    private async Task LoadBenchPackAsync()
    {
        try
        {
            var lanes = await _api.GetExpressLanesAsync();
            ExpressLanes.Clear();
            foreach (var lane in lanes.Lanes) ExpressLanes.Add(lane);
        }
        catch { /* optional */ }
        try
        {
            var sources = await _api.GetReferralSourcesAsync();
            ReferralSources.Clear();
            foreach (var s in sources.Sources) ReferralSources.Add(s);
            if (string.IsNullOrWhiteSpace(SelectedLeadSource) && ReferralSources.Count > 0)
                SelectedLeadSource = ReferralSources[0];
        }
        catch { /* optional */ }
        try
        {
            var shops = await _api.GetShopsAsync();
            Shops.Clear();
            foreach (var shop in shops.Shops) Shops.Add(shop);
            if (string.IsNullOrWhiteSpace(SelectedShopId) && Shops.Count > 0)
                SelectedShopId = Shops[0].Id;
        }
        catch { /* optional */ }
    }

    public void ApplyExpressLane(ExpressLaneDto lane)
    {
        SelectedExpressLaneId = lane.Id;
        Fault = lane.Fault;
        ExpressHint = $"Express: {lane.Label} — tests focused for this repair.";
        var wanted = new HashSet<string>(lane.Tests, StringComparer.OrdinalIgnoreCase);
        foreach (var test in IntakeTests)
        {
            if (wanted.Contains(test.Label))
            {
                test.IsPass = false;
                test.IsFail = false;
                test.IsNa = false;
            }
        }
        foreach (var label in lane.Tests)
        {
            if (IntakeTests.All(t => !string.Equals(t.Label, label, StringComparison.OrdinalIgnoreCase)))
                IntakeTests.Add(new IntakeTestItem { Id = label, Label = label });
        }
    }

    public void RefreshModelsForBrand()
    {
        Models.Clear();
        var brand = SelectedBrand ?? "Apple";
        Make = brand;
        if (_modelsByBrand.TryGetValue(brand, out var list))
        {
            foreach (var m in list) Models.Add(m);
        }
        if (Models.Count > 0 && (string.IsNullOrWhiteSpace(SelectedModel) || !Models.Contains(SelectedModel)))
            SelectedModel = Models[0];
        if (!string.IsNullOrWhiteSpace(SelectedModel))
            Model = SelectedModel!;
    }

    partial void OnSelectedBrandChanged(string? value)
    {
        if (!string.IsNullOrWhiteSpace(value)) Make = value;
    }

    partial void OnSelectedModelChanged(string? value)
    {
        if (!string.IsNullOrWhiteSpace(value)) Model = value;
    }

    partial void OnCustomModelChanged(string value)
    {
        if (!string.IsNullOrWhiteSpace(value)) Model = value.Trim();
    }

    public void SetPhotoPath(string kind, string path)
    {
        var slot = PhotoSlots.FirstOrDefault(s => s.Kind == kind);
        if (slot is null) return;
        slot.Path = path;
        RefreshPhotoSummary();
    }

    private void RefreshPhotoSummary()
    {
        SoftenPhonePhotoRequirements();
        var have = PhotoSlots.Count(s => !string.IsNullOrWhiteSpace(s.Path));
        var need = PhotoSlots.Where(s => s.Required && string.IsNullOrWhiteSpace(s.Path)).Select(s => s.Label).ToList();
        PhotoSummary = need.Count == 0
            ? (have == 0
                ? "No photos attached — fine for a standard phone book-in."
                : $"{have} photo(s) attached.")
            : $"Still need: {string.Join(", ", need)}";
    }

    partial void OnDeviceTypeChanged(string value) => RefreshPhotoSummary();

    [RelayCommand]
    private void Back()
    {
        if (Step > 1) Step--;
        Error = null;
    }

    [RelayCommand]
    private async Task NextAsync()
    {
        Error = null;
        try
        {
            ValidateStep(Step);
            if (Step < StepCount) Step++;
            if (Step == 5) await RefreshQuoteStepAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private void ValidateStep(int step)
    {
        switch (step)
        {
            case 1:
                if (string.IsNullOrWhiteSpace(CustomerName))
                    throw new InvalidOperationException("Enter the customer name.");
                break;
            case 2:
                SyncDeviceFields();
                if (string.IsNullOrWhiteSpace(Make) || string.IsNullOrWhiteSpace(Model))
                    throw new InvalidOperationException("Pick a brand and model (or type a custom model).");
                break;
            case 3:
                if (string.IsNullOrWhiteSpace(Fault))
                    throw new InvalidOperationException("Enter what’s wrong (or tap a fault chip / express lane).");
                break;
            case 4:
                ValidateOptionalCondition();
                break;
            case 5:
                // Quote template and diagnostic fee are optional at intake.
                break;
            case 6:
                if (!NoticesAcknowledged)
                    throw new InvalidOperationException("Show the written repair notices and tick that they were provided.");
                break;
        }
    }

    private void SyncDeviceFields()
    {
        if (!string.IsNullOrWhiteSpace(CustomModel)) Model = CustomModel.Trim();
        else if (!string.IsNullOrWhiteSpace(SelectedModel)) Model = SelectedModel!;
        if (!string.IsNullOrWhiteSpace(SelectedBrand)) Make = SelectedBrand!;
    }

    private void ValidateOptionalCondition()
    {
        foreach (var t in IntakeTests.Where(t => t.Result is "fail" or "unable"))
        {
            if (string.IsNullOrWhiteSpace(t.Reason))
                throw new InvalidOperationException($"Add a reason for “{t.Label}” ({t.Result}).");
        }
        if (PowersOn == "unable" && string.IsNullOrWhiteSpace(UnableToTestReason))
            throw new InvalidOperationException("Say why intake testing could not be completed.");
        if (!string.IsNullOrWhiteSpace(AccessInstructions) &&
            (AccessInstructions.Contains("pin", StringComparison.OrdinalIgnoreCase) ||
             AccessInstructions.Contains("password", StringComparison.OrdinalIgnoreCase) ||
             AccessInstructions.Contains("passcode", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("Do not store customer PINs or account passwords. Record only unlock instructions staff need.");
        }
    }

    private async Task RefreshQuoteStepAsync()
    {
        await LoadDiagnosticFeeAsync();
        try
        {
            var templates = await _api.GetQuoteTemplatesAsync();
            QuoteTemplates.Clear();
            var brand = (SelectedBrand ?? Make ?? "").Trim();
            var modelToken = (SelectedModel ?? Model ?? CustomModel ?? "").Trim().Split(' ').FirstOrDefault() ?? "";
            var faultText = Fault.Trim();
            IEnumerable<QuoteTemplateDto> ranked = templates.Templates;
            if (!string.IsNullOrWhiteSpace(brand) || !string.IsNullOrWhiteSpace(faultText))
            {
                ranked = templates.Templates
                    .OrderByDescending(t =>
                        (!string.IsNullOrWhiteSpace(brand) && t.Brand.Contains(brand, StringComparison.OrdinalIgnoreCase) ? 2 : 0)
                        + (!string.IsNullOrWhiteSpace(modelToken) && t.Model.Contains(modelToken, StringComparison.OrdinalIgnoreCase) ? 2 : 0)
                        + (!string.IsNullOrWhiteSpace(faultText) && (
                            t.Fault.Contains(faultText, StringComparison.OrdinalIgnoreCase)
                            || faultText.Contains(t.Fault, StringComparison.OrdinalIgnoreCase)) ? 3 : 0));
            }
            foreach (var t in ranked.Take(12)) QuoteTemplates.Add(t);
            if (SelectedQuoteTemplate is not null &&
                QuoteTemplates.All(t => t.Id != SelectedQuoteTemplate.Id))
            {
                SelectedQuoteTemplate = null;
            }
            QuoteStepHint = QuoteTemplates.Count == 0
                ? "No quote templates matched — leave blank for assessment-first, then build the quote on the ticket."
                : "Optional: apply a matching template after check-in. Diagnostic fee comes from Settings.";
        }
        catch
        {
            QuoteStepHint = "Quote templates unavailable right now — you can still check in and quote on the ticket.";
        }

        if (!string.IsNullOrWhiteSpace(Fault) && _catalog?.RepairGuideAud is { Count: > 0 })
        {
            var guide = _catalog.RepairGuideAud.FirstOrDefault(g =>
                g.Fault.Contains(Fault, StringComparison.OrdinalIgnoreCase)
                || Fault.Contains(g.Fault.Split('/')[0].Trim(), StringComparison.OrdinalIgnoreCase));
            if (guide is not null)
                GuideHint = $"{guide.Fault}: typical labour A${guide.LabourFrom}–A${guide.LabourTo} (part cost on top). {guide.Note}";
        }
    }

    private void RefreshReviewSummary()
    {
        SyncDeviceFields();
        var customer = string.IsNullOrWhiteSpace(SelectedCustomerId)
            ? $"{CustomerName.Trim()} (new)"
            : $"{CustomerName.Trim()} (existing)";
        var device = $"{Make} {Model}".Trim();
        var fee = CollectDiagnosticAfter ? $" · take diagnostic {Money.Aud(_diagnosticFeeCents)}" : "";
        var template = SelectedQuoteTemplate is null ? "" : $" · template {SelectedQuoteTemplate.Name}";
        var label = PrintLabelAfter ? " · print label" : "";
        ReviewSummary =
            $"{customer}\n{device} · {DeviceType}\n{Fault.Trim()}\n"
            + $"Intake: {(IntakeMode is "repair" or "accepted" ? "accepted for repair" : "assessment / quote first")}"
            + $" · {Priority}"
            + (string.IsNullOrWhiteSpace(PromisedOn) ? "" : $" · promised {PromisedOn.Trim()}")
            + $"{template}{fee}{label}";
    }

    public void MarkAllTestsOk()
    {
        foreach (var t in IntakeTests)
        {
            t.IsPass = true;
        }
    }

    public void ClearTests()
    {
        foreach (var t in IntakeTests)
        {
            t.IsPass = false;
            t.IsFail = false;
            t.IsNa = false;
            t.IsUnable = false;
            t.Reason = "";
        }
    }

    private async Task LoadIntakeNoticesAsync()
    {
        try
        {
            var pack = await _api.GetIntakeNoticesAsync(true);
            IntakeNotices.Clear();
            foreach (var n in pack.Notices) IntakeNotices.Add(n);
            NoticesPreview = string.Join("\n\n", pack.Notices.Select(n => $"{n.Title}\n{n.Body}"));
        }
        catch (Exception ex)
        {
            NoticesPreview = $"Could not load notice templates: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task LookupImeiAsync()
    {
        Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(Imei)) throw new InvalidOperationException("Enter an IMEI first.");
            var result = await _api.LookupImeiAsync(Imei.Trim());
            Imei = result.Imei;
            if (!string.IsNullOrWhiteSpace(result.Brand))
            {
                SelectedBrand = Brands.FirstOrDefault(b => b.Equals(result.Brand, StringComparison.OrdinalIgnoreCase)) ?? result.Brand;
                Make = SelectedBrand ?? result.Brand;
                RefreshModelsForBrand();
            }
            if (!string.IsNullOrWhiteSpace(result.Model))
            {
                if (Models.Contains(result.Model)) SelectedModel = result.Model;
                else CustomModel = result.Model;
                Model = result.Model;
            }
            var bits = new List<string>();
            if (!result.Configured) bits.Add("API not configured");
            bits.Add(result.ValidChecksum ? "checksum OK" : "checksum failed");
            if (!string.IsNullOrWhiteSpace(result.Carrier)) bits.Add(result.Carrier);
            ImeiLookupHint = string.IsNullOrWhiteSpace(result.Message)
                ? string.Join(" · ", bits)
                : $"{result.Message} · {string.Join(" · ", bits)}";
            Info = result.Configured && (!string.IsNullOrWhiteSpace(result.Brand) || !string.IsNullOrWhiteSpace(result.Model))
                ? "IMEI details applied to brand/model."
                : result.Message;
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task LookupScanAsync()
    {
        Error = null;
        try
        {
            var result = await _api.IntakeLookupAsync(ScanRaw.Trim());
            if (!string.IsNullOrWhiteSpace(result.Brand))
            {
                SelectedBrand = Brands.FirstOrDefault(b => b.Equals(result.Brand, StringComparison.OrdinalIgnoreCase)) ?? result.Brand;
                Make = SelectedBrand ?? result.Brand!;
                RefreshModelsForBrand();
            }
            if (!string.IsNullOrWhiteSpace(result.Model))
            {
                if (Models.Contains(result.Model!)) SelectedModel = result.Model;
                else CustomModel = result.Model!;
                Model = result.Model!;
            }
            if (!string.IsNullOrWhiteSpace(result.Imei)) Imei = result.Imei!;
            if (result.Customer is not null)
            {
                SelectedCustomerId = result.Customer.Id;
                CustomerName = result.Customer.Name;
                CustomerPhone = result.Customer.Phone;
                CustomerEmail = result.Customer.Email ?? "";
                CustomerHint = $"Returning customer · {result.Customer.Name}";
            }
            FaultChips.Clear();
            foreach (var chip in result.FaultChips) FaultChips.Add(chip);
            Info = "Scan applied. Confirm customer and device, then continue through the intake steps.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SearchCustomersAsync()
    {
        CustomerMatches.Clear();
        var q = string.IsNullOrWhiteSpace(CustomerPhone) ? CustomerName : CustomerPhone;
        if (string.IsNullOrWhiteSpace(q) || q.Trim().Length < 2) return;
        try
        {
            var result = await _api.GetCustomersAsync(q.Trim());
            foreach (var c in result.Customers.Take(8)) CustomerMatches.Add(c);
            if (CustomerMatches.Count == 0)
                CustomerHint = "No match — a new customer will be created.";
        }
        catch { /* ignore search noise */ }
    }

    public void UseCustomer(CustomerDto customer)
    {
        SelectedCustomerId = customer.Id;
        CustomerName = customer.Name;
        CustomerPhone = customer.Phone;
        CustomerEmail = customer.Email ?? "";
        CustomerHint = $"Using existing customer · {customer.Name}";
        CustomerMatches.Clear();
    }

    public void ClearCustomerLink()
    {
        SelectedCustomerId = null;
        CustomerHint = "New customer will be created on check-in.";
    }

    public void ApplyFaultChip(string chip)
    {
        Fault = string.IsNullOrWhiteSpace(Fault) ? chip : $"{Fault}; {chip}";
        var guide = _catalog?.RepairGuideAud.FirstOrDefault(g =>
            g.Fault.Contains(chip, StringComparison.OrdinalIgnoreCase) || chip.Contains(g.Fault.Split('/')[0].Trim(), StringComparison.OrdinalIgnoreCase));
        if (guide is not null)
            GuideHint = $"{guide.Fault}: typical labour A${guide.LabourFrom}–A${guide.LabourTo} (part cost on top). {guide.Note}";
    }

    [RelayCommand]
    private async Task LoadFaultChipsAsync()
    {
        try
        {
            var result = await _api.GetFaultChipsAsync();
            FaultChips.Clear();
            foreach (var chip in result.Chips) FaultChips.Add(chip);
        }
        catch
        {
            if (FaultChips.Count == 0)
            {
                foreach (var chip in new[] { "Screen", "Battery", "Charge port", "Camera", "Speaker", "Liquid", "No power", "Software" })
                    FaultChips.Add(chip);
            }
        }
    }

    public void SetPromisedDate(DateTimeOffset? date)
    {
        PromisedOn = date is null ? "" : date.Value.ToString("yyyy-MM-dd");
        _ = CheckPromiseAsync();
    }

    [RelayCommand]
    private async Task CheckPromiseAsync()
    {
        PromiseWarning = null;
        if (string.IsNullOrWhiteSpace(PromisedOn)) return;
        try
        {
            var load = await _api.GetPromiseLoadAsync(PromisedOn.Trim());
            PromiseWarning = load.Warning;
        }
        catch (Exception ex) { PromiseWarning = ex.Message; }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        Busy = true; Error = null; Info = null;
        try
        {
            for (var s = 1; s <= 6; s++) ValidateStep(s);
            SyncDeviceFields();
            SoftenPhonePhotoRequirements();
            var missingPhotos = PhotoSlots.Where(s => s.Required && string.IsNullOrWhiteSpace(s.Path)).Select(s => s.Label).ToList();
            if (missingPhotos.Count > 0)
                throw new InvalidOperationException($"Photos required: {string.Join(", ", missingPhotos)}.");

            await CheckPromiseAsync();
            if (!string.IsNullOrWhiteSpace(PromiseWarning) && PromiseWarning.Contains("overload", StringComparison.OrdinalIgnoreCase))
                Info = PromiseWarning;

            string customerId;
            if (!string.IsNullOrWhiteSpace(SelectedCustomerId))
            {
                customerId = SelectedCustomerId!;
            }
            else
            {
                var customer = await _api.CreateCustomerAsync(CustomerName.Trim(), CustomerPhone.Trim(), CustomerEmail.Trim());
                customerId = customer.Id;
            }

            var intakeChecks = IntakeTests
                .Where(t => t.Result is not null)
                .Select(t => new { label = t.Label, result = t.Result, reason = string.IsNullOrWhiteSpace(t.Reason) ? null : t.Reason.Trim() })
                .ToList();

            var job = await _api.CreateJobAsync(new
            {
                customerId,
                deviceType = DeviceType is "tablet" or "laptop" or "desktop" ? DeviceType : "phone",
                brand = Make.Trim(),
                model = Model.Trim(),
                fault = Fault.Trim(),
                intakeMode = IntakeMode is "repair" or "accepted" ? "repair" : "assessment",
                priority = Priority is "urgent" or "same_day" ? Priority : "normal",
                damage = Damage.Trim(),
                accessories = Accessories.Trim(),
                imei = Imei.Trim(),
                serialNumber = SerialNumber.Trim(),
                promisedOn = string.IsNullOrWhiteSpace(PromisedOn) ? null : PromisedOn.Trim(),
                leadSource = string.IsNullOrWhiteSpace(SelectedLeadSource) ? null : SelectedLeadSource.Trim(),
                shopId = string.IsNullOrWhiteSpace(SelectedShopId) ? null : SelectedShopId.Trim(),
                expressLane = string.IsNullOrWhiteSpace(SelectedExpressLaneId) ? null : SelectedExpressLaneId.Trim(),
                intakeChecks,
                powersOn = PowersOn is "no" or "unable" ? PowersOn : "yes",
                unableToTestReason = string.IsNullOrWhiteSpace(UnableToTestReason) ? null : UnableToTestReason.Trim(),
                accessInstructions = string.IsNullOrWhiteSpace(AccessInstructions) ? null : AccessInstructions.Trim(),
                familyVisitId = LinkFamilyVisit
                    ? (string.IsNullOrWhiteSpace(ExistingFamilyVisitId) ? null : ExistingFamilyVisitId.Trim())
                    : null,
                familyVisitLabel = LinkFamilyVisit
                    ? (string.IsNullOrWhiteSpace(FamilyVisitLabel) ? "Family visit" : FamilyVisitLabel.Trim())
                    : null,
            });

            var templateId = SelectedQuoteTemplate?.Id;
            if (string.IsNullOrWhiteSpace(templateId) && !string.IsNullOrWhiteSpace(SelectedExpressLaneId))
            {
                try
                {
                    var templates = await _api.GetQuoteTemplatesAsync();
                    var lane = ExpressLanes.FirstOrDefault(l => l.Id == SelectedExpressLaneId);
                    var match = templates.Templates.FirstOrDefault(t =>
                        lane != null &&
                        t.Fault.Contains(lane.TemplateFault, StringComparison.OrdinalIgnoreCase) &&
                        (string.IsNullOrWhiteSpace(Make) || t.Brand.Contains(Make, StringComparison.OrdinalIgnoreCase)) &&
                        (string.IsNullOrWhiteSpace(Model) || t.Model.Contains(Model.Split(' ').FirstOrDefault() ?? Model, StringComparison.OrdinalIgnoreCase)));
                    templateId = match?.Id;
                }
                catch { /* template optional */ }
            }
            if (!string.IsNullOrWhiteSpace(templateId))
            {
                try { await _api.ApplyQuoteTemplateAsync(job.Id, templateId!); }
                catch { /* template optional */ }
            }

            foreach (var slot in PhotoSlots.Where(s => !string.IsNullOrWhiteSpace(s.Path)))
            {
                await _api.UploadJobPhotoAsync(job.Id, slot.Path!, slot.Kind);
            }

            try
            {
                await _api.DeliverJobNoticesAsync(job.Id, "shown");
            }
            catch { /* notices optional if server older */ }
            try
            {
                await _api.CheckInPackAsync(job.Id, SendCheckInSms, DeliverTermsAfter);
            }
            catch
            {
                if (DeliverTermsAfter)
                {
                    try { await _api.DeliverTermsAsync(job.Id); } catch { /* optional */ }
                }
            }
            if (CollectDiagnosticAfter)
            {
                try
                {
                    await LoadDiagnosticFeeAsync();
                    await _api.DiagnosticPayAsync(job.Id, _diagnosticFeeCents);
                    Info = $"Diagnostic payment saved ({Money.Aud(_diagnosticFeeCents)}).";
                }
                catch (Exception ex)
                {
                    Info = $"Ticket created, but diagnostic payment failed: {ex.Message}";
                }
            }
            if (CreateSigningLinkAfter)
            {
                try
                {
                    var link = await _api.SigningLinkAsync(job.Id, "intake");
                    var linkBit = link.LocalOnly ? $"Local signing link: {link.Url}" : $"Customer signing link: {link.Url}";
                    Info = string.IsNullOrWhiteSpace(Info) ? linkBit : $"{Info}\n{linkBit}";
                }
                catch (Exception ex)
                {
                    Info = string.IsNullOrWhiteSpace(Info)
                        ? $"Ticket created; signing link unavailable: {ex.Message}"
                        : $"{Info}\nSigning link unavailable: {ex.Message}";
                }
            }
            if (PrintLabelAfter)
            {
                await _api.EnqueuePrintAsync("label", $"/api/jobs/{Uri.EscapeDataString(job.Id)}/label.pdf", $"Job {job.Number}", job.Id);
            }
            Created?.Invoke(job.Id);
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { Busy = false; }
    }
}

public partial class JobDetailViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private DispatcherTimer? _consentPollTimer;
    private string? _pendingTerminalConsentId;
    private bool _consentPollBusy;

    public JobDetailViewModel(ApiClient api) => _api = api;

    public string JobId { get; set; } = "";
    [ObservableProperty] private JobBundleDto? bundle;
    [ObservableProperty] private string noteText = "";
    [ObservableProperty] private string trayLocation = "";
    [ObservableProperty] private string scanBarcode = "";
    [ObservableProperty] private string partSearchQuery = "";
    [ObservableProperty] private string collectorName = "";
    [ObservableProperty] private string statusText = "";
    [ObservableProperty] private string stageText = "";
    [ObservableProperty] private string nextActionText = "";
    [ObservableProperty] private string deviceSummary = "";
    [ObservableProperty] private string intakeSummary = "";
    [ObservableProperty] private string customerName = "";
    [ObservableProperty] private string customerPhone = "";
    [ObservableProperty] private string faultText = "";
    [ObservableProperty] private string moneyText = "";
    [ObservableProperty] private string partsEta = "";
    [ObservableProperty] private string partsEtaNote = "";
    [ObservableProperty] private string warrantyIssue = "";
    [ObservableProperty] private string depositAmount = "50.00";
    [ObservableProperty] private string depositMethod = "cash";
    [ObservableProperty] private string partsOrderDescription = "";
    [ObservableProperty] private string partsOrderSku = "";
    [ObservableProperty] private string partsOrderEta = "";
    [ObservableProperty] private string promisedOn = "";
    [ObservableProperty] private string priority = "normal";
    [ObservableProperty] private string? selectedPresetId;
    [ObservableProperty] private string knowledgeText = "";
    [ObservableProperty] private string marginText = "";
    [ObservableProperty] private string explainText = "";
    [ObservableProperty] private string statusLinkText = "";
    [ObservableProperty] private string waitPageUrl = "";
    [ObservableProperty] private string offlineHint = "";
    [ObservableProperty] private string conflictText = "";
    [ObservableProperty] private string quoteStatusText = "";
    [ObservableProperty] private string quoteSummaryText = "";
    [ObservableProperty] private string quotePaymentSummaryText = "";
    [ObservableProperty] private string quotePolicyText = "";
    [ObservableProperty] private string discountDescription = "Goodwill discount";
    [ObservableProperty] private string discountAmount = "";
    [ObservableProperty] private string authorisedLabourAmount = "";
    [ObservableProperty] private string pendingLabourBarcode = "";
    [ObservableProperty] private bool showLabourChooser;
    [ObservableProperty] private Visibility labourChooserVisibility = Visibility.Collapsed;
    [ObservableProperty] private bool quoteIsDraft;
    [ObservableProperty] private bool isSoftQuote;
    [ObservableProperty] private Visibility softQuoteVisibility = Visibility.Collapsed;
    [ObservableProperty] private string checklistTemplateKey = "general";
    [ObservableProperty] private string newCheckLabel = "";
    [ObservableProperty] private string convertDeposit = "";
    [ObservableProperty] private string benchSticky = "";
    [ObservableProperty] private string warrantyText = "";
    [ObservableProperty] private string warrantyDaysText = "90";
    [ObservableProperty] private string? selectedQuoteTemplateId;
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;
    [ObservableProperty] private bool busy;
    public ObservableCollection<QuoteLineDto> QuoteLines { get; } = new();
    public ObservableCollection<QuoteOptionDto> QuoteOptions { get; } = new();
    public ObservableCollection<LabourChoiceDto> LabourChoices { get; } = new();
    public ObservableCollection<QuoteTemplateDto> QuoteTemplates { get; } = new();
    public ObservableCollection<InventoryPartDto> PartSearchResults { get; } = new();
    public ObservableCollection<string> CustomerHistoryLines { get; } = new();
    public ObservableCollection<PhotoCompareItemDto> IntakePhotos { get; } = new();
    public ObservableCollection<PhotoCompareItemDto> HandoverPhotos { get; } = new();
    public ObservableCollection<string> SmsLines { get; } = new();
    [ObservableProperty] private string photoCompareHeader = "";
    [ObservableProperty] private string portalUrl = "";
    [ObservableProperty] private string customerDisplayUrl = "";
    [ObservableProperty] private string smsStatusHint = "";
    [ObservableProperty] private string timerText = "No bench timer on this ticket.";
    [ObservableProperty] private string familyVisitText = "";
    [ObservableProperty] private string activeTimerId = "";
    [ObservableProperty] private string photoGateHint = "Handover photos recommended before ready (enable the shop rule in Settings).";
    [ObservableProperty] private string consentStatusHint = "Consent requests will appear here.";
    [ObservableProperty] private string consentSigningUrl = "";
    [ObservableProperty] private string consentQrNote = "Signing link ready for the customer. On-screen QR image comes in a later build — open or share the link for now.";
    [ObservableProperty] private Visibility consentQrNoteVisibility = Visibility.Collapsed;
    public ObservableCollection<string> ConsentLines { get; } = new();

    partial void OnShowLabourChooserChanged(bool value) =>
        LabourChooserVisibility = value ? Visibility.Visible : Visibility.Collapsed;
    public ObservableCollection<PaymentDto> Payments { get; } = new();
    public ObservableCollection<CheckDto> Checks { get; } = new();
    public ObservableCollection<PresetDto> Presets { get; } = new();
    public ObservableCollection<string> HandoverSteps { get; } = new();
    public ObservableCollection<string> PhotoLabels { get; } = new();
    public ObservableCollection<NoteDto> Notes { get; } = new();
    public ObservableCollection<JobEventDto> Timeline { get; } = new();
    public ObservableCollection<WorkflowStatusDto> AllowedStatuses { get; } = new();
    public ObservableCollection<JobTimerDto> Timers { get; } = new();
    public ObservableCollection<JobSupplierOrderDto> SupplierOrders { get; } = new();
    public ObservableCollection<string> FamilyJobLines { get; } = new();

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (string.IsNullOrWhiteSpace(JobId)) return;
        Busy = true; Error = null;
        try
        {
            Bundle = await _api.GetJobAsync(JobId);
            var statusLabel = Bundle.Workflow?.StatusLabel ?? TicketLabels.Status(Bundle.Job.Status);
            var stageLabel = Bundle.Workflow?.StageLabel ?? TicketLabels.Stage(Bundle.Job.Status);
            var brand = Bundle.Job.Brand ?? Bundle.Job.Make ?? "";
            StatusText = $"{Bundle.Job.Number} · {brand} {Bundle.Job.Model}".Trim() + $" · {statusLabel}";
            StageText = $"Stage: {stageLabel}";
            NextActionText = Bundle.Workflow?.NextAction ?? Bundle.Job.NextAction ?? TicketLabels.Status(Bundle.Job.Status);
            DeviceSummary = $"{Bundle.Job.DeviceType ?? "device"} · IMEI {Bundle.Job.Imei ?? "—"} · S/N {Bundle.Job.SerialNumber ?? "—"}";
            IsSoftQuote = Bundle.Job.IsSoftQuote;
            SoftQuoteVisibility = Visibility.Collapsed;
            IntakeSummary =
                $"Priority: {Bundle.Workflow?.PriorityLabel ?? TicketLabels.Priority(Bundle.Job.Priority)}"
                + (IsSoftQuote ? " · Legacy soft quote" : "")
                + $" · Intake: {(Bundle.Job.IntakeMode == "repair" ? "Accepted for repair" : "Assessment")}"
                + (string.IsNullOrWhiteSpace(Bundle.Job.Damage) ? "" : $" · Damage: {Bundle.Job.Damage}")
                + (string.IsNullOrWhiteSpace(Bundle.Job.Accessories) ? "" : $" · Acc: {Bundle.Job.Accessories}")
                + (string.IsNullOrWhiteSpace(Bundle.Job.TermsDeliveredAt) ? " · Terms not given yet" : " · Terms given");
            CustomerName = Bundle.Customer.Name;
            CustomerPhone = Bundle.Customer.Phone;
            FaultText = Bundle.Job.Fault ?? "";
            PromisedOn = Bundle.Job.PromisedOn ?? "";
            Priority = Bundle.Job.Priority ?? "normal";
            MoneyText = $"Parts {Money.Aud(Bundle.Money.PartsCents)} · Labour {Money.Aud(Bundle.Money.LabourCents)} · Total {Money.Aud(Bundle.Money.TotalCents)} · Due {Money.Aud(Bundle.Money.RepairDueCents + Bundle.Money.DiagnosticDueCents)}";
            if (Bundle.Margin is not null)
            {
                MarginText = $"Contribution {Money.Aud(Bundle.Margin.ContributionCents)} (parts sell {Money.Aud(Bundle.Margin.PartSellCents)} − cost {Money.Aud(Bundle.Margin.PartCostCents)} + labour {Money.Aud(Bundle.Margin.LabourCents)})";
                ExplainText = string.Join("\n", Bundle.Margin.Explanation);
            }
            TrayLocation = Bundle.Job.Tray ?? "";
            PartsEta = Bundle.Job.PartsEta ?? "";
            PartsEtaNote = Bundle.Job.PartsEtaNote ?? "";
            QuotePolicyText = Bundle.PolicyText ?? "";
            QuoteIsDraft = string.Equals(Bundle.Quote?.Status, "draft", StringComparison.OrdinalIgnoreCase);
            var quoteStatus = Bundle.Quote?.Status ?? "none";
            QuoteStatusText = quoteStatus switch
            {
                "draft" => $"Draft quote v{Bundle.Quote!.Version}",
                "issued" => $"Issued quote v{Bundle.Quote!.Version}" + (string.IsNullOrWhiteSpace(Bundle.Quote.ExpiresOn) ? "" : $" · expires {Bundle.Quote.ExpiresOn}"),
                "approved" => $"Approved quote v{Bundle.Quote!.Version}",
                "declined" => "Quote declined",
                "superseded" => "Superseded quote",
                _ => "No quote yet — scan a part to start"
            };
            if (Bundle.NeedsFreshApproval)
                QuoteStatusText += " · needs fresh approval before another charge";
            var summary = Bundle.Quote?.Summary;
            if (summary is not null)
            {
                var discountBit = summary.DiscountCents == 0 ? "" : $" · Discount {Money.Aud(summary.DiscountCents)}";
                QuoteSummaryText =
                    $"Parts {Money.Aud(summary.PartsCents)} · Labour {Money.Aud(summary.LabourCents)}{discountBit}"
                    + $" · GST incl. {Money.Aud(summary.GstCents)} · Total {Money.Aud(summary.TotalCents)}";
            }
            else
            {
                QuoteSummaryText = "Scanning a part does not take it out of stock until the quote is approved.";
            }
            QuoteLines.Clear();
            foreach (var line in Bundle.Quote?.Summary?.Lines ?? Bundle.Quote?.Lines ?? [])
                QuoteLines.Add(line);
            await LoadQuoteOptionsAsync();
            try
            {
                var pay = await _api.GetQuotePaymentSummaryAsync(JobId);
                QuotePaymentSummaryText =
                    $"Balance {Money.Aud(pay.BalanceCents)} · suggested deposit {Money.Aud(pay.SuggestedDepositCents)}"
                    + (pay.CreditCents > 0 ? $" · diagnostic credit {Money.Aud(pay.CreditCents)}" : "");
                if (pay.SuggestedDepositCents > 0 && string.IsNullOrWhiteSpace(DepositAmount))
                    DepositAmount = (pay.SuggestedDepositCents / 100m).ToString("0.00");
            }
            catch { QuotePaymentSummaryText = ""; }
            Payments.Clear();
            foreach (var p in Bundle.Payments)
                Payments.Add(p);
            Checks.Clear();
            foreach (var c in Bundle.Checks) Checks.Add(c);
            PhotoLabels.Clear();
            foreach (var a in Bundle.Attachments)
                PhotoLabels.Add($"{a.Kind}: {a.Filename}");
            BenchSticky = Bundle.Job.BenchSticky ?? "";
            try
            {
                var templates = await _api.GetQuoteTemplatesAsync();
                QuoteTemplates.Clear();
                foreach (var t in templates.Templates) QuoteTemplates.Add(t);
            }
            catch { /* optional */ }
            try
            {
                var warranty = await _api.GetWarrantyAsync(JobId);
                WarrantyDaysText = warranty.WarrantyDays.ToString();
                WarrantyText = warranty.StartsOn is null
                    ? $"Warranty window: {warranty.WarrantyDays} days (starts at handover)"
                    : warranty.Active
                        ? $"Warranty active · {warranty.DaysLeft} day(s) left · ends {warranty.EndsOn}"
                        : $"Warranty ended {warranty.EndsOn}";
                if (warranty.Fitted.Count > 0)
                    WarrantyText += " · fitted " + string.Join(", ", warranty.Fitted.Select(f => f.Name));
            }
            catch { WarrantyText = ""; }
            try
            {
                var history = await _api.GetCustomerHistoryAsync(Bundle.Customer.Id);
                CustomerHistoryLines.Clear();
                foreach (var row in history.Jobs.Take(8))
                    CustomerHistoryLines.Add(row.DisplayLine);
            }
            catch { CustomerHistoryLines.Clear(); }
            try
            {
                var compare = await _api.GetPhotoCompareAsync(JobId);
                IntakePhotos.Clear();
                HandoverPhotos.Clear();
                foreach (var p in compare.Intake) IntakePhotos.Add(p);
                foreach (var p in compare.Handover) HandoverPhotos.Add(p);
                PhotoCompareHeader = HandoverPhotos.Count == 0
                    ? $"Intake photos: {IntakePhotos.Count} — add handover photos before the customer signs"
                    : $"Compare · {IntakePhotos.Count} intake · {HandoverPhotos.Count} handover";
            }
            catch { PhotoCompareHeader = ""; IntakePhotos.Clear(); HandoverPhotos.Clear(); }
            try
            {
                var sms = await _api.GetJobSmsAsync(JobId);
                SmsLines.Clear();
                foreach (var m in sms.Messages.Take(8)) SmsLines.Add(m.DisplayLine);
                SmsStatusHint = sms.Messages.Count == 0
                    ? "No SMS on this ticket yet"
                    : sms.Messages[0].StatusLabel;
            }
            catch { SmsLines.Clear(); SmsStatusHint = ""; }
            Timers.Clear();
            ActiveTimerId = "";
            foreach (var t in Bundle.Timers)
            {
                Timers.Add(t);
                if (t.IsRunning || t.IsPaused) ActiveTimerId = t.Id;
            }
            TimerText = Timers.Count == 0
                ? "No bench timer on this ticket."
                : string.Join(" · ", Timers.Take(3).Select(t => t.DisplayLine));
            SupplierOrders.Clear();
            foreach (var o in Bundle.SupplierOrders) SupplierOrders.Add(o);
            FamilyJobLines.Clear();
            if (Bundle.FamilyVisit?.Jobs.Count > 0)
            {
                FamilyVisitText = Bundle.FamilyVisit.Label;
                foreach (var j in Bundle.FamilyVisit.Jobs) FamilyJobLines.Add(j.DisplayLine);
            }
            else
            {
                FamilyVisitText = string.IsNullOrWhiteSpace(Bundle.Job.FamilyVisitLabel)
                    ? "Not linked to a multi-device visit."
                    : Bundle.Job.FamilyVisitLabel!;
            }
            try
            {
                var floor = await _api.GetShopFloorSettingsAsync();
                PhotoGateHint = floor.RequireHandoverPhotoBeforeReady
                    ? "Shop rule: attach a handover photo before Mark ready."
                    : "Handover photos recommended before ready.";
            }
            catch { /* older server */ }
            WaitPageUrl = string.IsNullOrWhiteSpace(Bundle.Job.Number) ? "" : _api.PublicWaitUrl(Bundle.Job.Number);
            OfflineHint = _api.PendingOffline > 0
                ? $"{_api.PendingOffline} offline change(s) queued — notes, tray, and checks sync when the server answers."
                : (_api.IsOnline ? "" : "Server offline — notes, tray moves, and checks can still be queued.");
            Notes.Clear();
            foreach (var n in Bundle.Notes.AsEnumerable().Reverse().Take(40)) Notes.Add(n);
            Timeline.Clear();
            foreach (var e in Bundle.Events.AsEnumerable().Reverse().Take(40)) Timeline.Add(e);
            AllowedStatuses.Clear();
            foreach (var s in Bundle.Workflow?.AllowedStatuses ?? []) AllowedStatuses.Add(s);
            var presets = await _api.GetPresetsAsync(Bundle.Job.Model);
            Presets.Clear();
            foreach (var p in presets.Presets) Presets.Add(p);
            if (!string.IsNullOrWhiteSpace(Bundle.Job.Model))
            {
                var knowledge = await _api.GetKnowledgeAsync(Bundle.Job.Model!);
                KnowledgeText = knowledge.Knowledge is null
                    ? "No model card yet."
                    : $"{knowledge.Knowledge.Body}\nGotchas: {knowledge.Knowledge.Gotchas}\nTools: {knowledge.Knowledge.TorqueNotes}";
            }
            var script = await _api.GetHandoverScriptAsync();
            HandoverSteps.Clear();
            foreach (var step in script.Steps) HandoverSteps.Add(step);
            await RefreshConsentsCoreAsync();
            if (!_suppressQuoteAutoCompose)
                await AutoComposeQuoteSuggestionsAsync(forceSeed: false);
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { Busy = false; }
    }

    private bool _suppressQuoteAutoCompose;
    private bool _autoApplyingTemplate;

    /// <summary>
    /// Suggest labour/template/parts for a draft quote. Never rewrites issued/approved
    /// pricing, never falls back to “first Screen service”, and never applies a template
    /// when more than one candidate matches — staff must pick explicitly.
    /// </summary>
    private async Task AutoComposeQuoteSuggestionsAsync(bool forceSeed)
    {
        if (Bundle?.Job is null || _suppressQuoteAutoCompose) return;
        _suppressQuoteAutoCompose = true;
        try
        {
            var quoteStatus = Bundle.Quote?.Status ?? "none";
            var canMutate = QuotePricingService.CanMutateQuotePricing(quoteStatus);

            // Prefer an unambiguous quote template when the draft is still empty.
            if (canMutate
                && string.IsNullOrWhiteSpace(SelectedQuoteTemplateId)
                && QuoteTemplates.Count > 0
                && QuoteLines.Count == 0)
            {
                var fault = (Bundle.Job.Fault ?? "").Trim();
                var model = (Bundle.Job.Model ?? "").Trim();
                var brand = (Bundle.Job.Brand ?? Bundle.Job.Make ?? "").Trim();
                var templateMatch = QuotePricingService.MatchQuoteTemplate(QuoteTemplates.ToList(), brand, model, fault);
                if (templateMatch.IsUnambiguous && templateMatch.Item is { } match)
                {
                    _autoApplyingTemplate = true;
                    SelectedQuoteTemplateId = match.Id;
                    _autoApplyingTemplate = false;
                    await _api.ApplyQuoteTemplateAsync(JobId, match.Id);
                    Info = $"Applied template “{match.DisplayLine}” (unambiguous match).";
                    Bundle = await _api.GetJobAsync(JobId);
                    QuoteLines.Clear();
                    foreach (var line in Bundle.Quote?.Lines ?? []) QuoteLines.Add(line);
                }
                else if (templateMatch.NeedsExplicitSelection && !string.IsNullOrWhiteSpace(templateMatch.Hint))
                {
                    Info = templateMatch.Hint;
                }
            }

            // Auto-select labour preset only when exactly one fault match — never Presets[0].
            if (string.IsNullOrWhiteSpace(SelectedPresetId) && Presets.Count > 0)
            {
                var presetMatch = QuotePricingService.MatchLabourPreset(Presets.ToList(), Bundle.Job.Fault);
                if (presetMatch.IsUnambiguous && presetMatch.Item is { } preset)
                    SelectedPresetId = preset.Id;
                else if (presetMatch.NeedsExplicitSelection && string.IsNullOrWhiteSpace(Info) && !string.IsNullOrWhiteSpace(presetMatch.Hint))
                    Info = presetMatch.Hint;
            }

            // Seed quality / labour options only for mutable drafts with an unambiguous catalogue match.
            if (canMutate && (forceSeed || QuoteOptions.Count == 0))
            {
                var catalogue = await _api.GetRepairCatalogueAsync();
                var serviceMatch = QuotePricingService.MatchRepairService(catalogue.Services, Bundle.Job.Fault);
                if (serviceMatch.IsUnambiguous && serviceMatch.Item is { } service)
                {
                    var brand = Bundle.Job.Brand ?? Bundle.Job.Make ?? "";
                    var model = Bundle.Job.Model ?? "";
                    if (string.IsNullOrWhiteSpace(brand) || string.IsNullOrWhiteSpace(model))
                    {
                        if (string.IsNullOrWhiteSpace(Info))
                            Info = "Set brand and model before seeding quality options.";
                    }
                    else
                    {
                        await _api.SeedQuoteOptionsAsync(JobId, service.Id, brand, model);
                        await LoadQuoteOptionsAsync();
                        if (string.IsNullOrWhiteSpace(Info))
                            Info = $"Suggested “{service.Name}” with quality options and labour from the catalogue.";
                    }
                }
                else if (serviceMatch.NeedsExplicitSelection && string.IsNullOrWhiteSpace(Info) && !string.IsNullOrWhiteSpace(serviceMatch.Hint))
                {
                    Info = serviceMatch.Hint;
                }
            }
            else if (!canMutate
                && string.IsNullOrWhiteSpace(Info)
                && (string.Equals(quoteStatus, "issued", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(quoteStatus, "approved", StringComparison.OrdinalIgnoreCase)))
            {
                Info = $"Quote is {quoteStatus} — pricing is locked. Use a revised draft to change scope.";
            }

            // Suggest compatible inventory parts from the device model (read-only browse).
            var modelQuery = (Bundle.Job.Model ?? "").Trim();
            if (!string.IsNullOrWhiteSpace(modelQuery) && PartSearchResults.Count == 0)
            {
                PartSearchQuery = modelQuery;
                try
                {
                    var parts = await _api.BrowseInventoryAsync(modelQuery);
                    PartSearchResults.Clear();
                    foreach (var p in parts.Parts.Take(12)) PartSearchResults.Add(p);
                }
                catch { /* inventory search optional */ }
            }
        }
        catch (Exception ex)
        {
            // Auto-compose must not block ticket load.
            if (string.IsNullOrWhiteSpace(Error)) Error = $"Quote suggestions: {ex.Message}";
        }
        finally
        {
            _suppressQuoteAutoCompose = false;
            _autoApplyingTemplate = false;
        }
    }

    partial void OnSelectedQuoteTemplateIdChanged(string? value)
    {
        if (_autoApplyingTemplate || _suppressQuoteAutoCompose) return;
        if (string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(JobId) || Busy) return;
        _ = AutoApplySelectedTemplateAsync(value);
    }

    private async Task AutoApplySelectedTemplateAsync(string templateId)
    {
        try
        {
            if (!QuotePricingService.CanMutateQuotePricing(Bundle?.Quote?.Status))
            {
                Error = "This quote’s pricing is locked. Create a revised draft before applying a template.";
                return;
            }
            _autoApplyingTemplate = true;
            await _api.ApplyQuoteTemplateAsync(JobId, templateId);
            Info = "Quote template applied.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { _autoApplyingTemplate = false; }
    }

    partial void OnSelectedPresetIdChanged(string? value)
    {
        // Selection alone does not consume stock; labour chooser / scan still attach parts.
        if (!string.IsNullOrWhiteSpace(value) && Presets.FirstOrDefault(p => p.Id == value) is { } preset)
            Info = $"Labour preset ready: {preset.RepairType}. Compatible parts are listed below — tap Add or scan a barcode.";
    }

    private async Task RefreshConsentsCoreAsync()
    {
        try
        {
            var list = await _api.GetJobConsentsAsync(JobId);
            ConsentLines.Clear();
            var pending = 0;
            foreach (var c in list.Consents)
            {
                if (string.Equals(c.Status, "pending", StringComparison.OrdinalIgnoreCase)) pending++;
                ConsentLines.Add(
                    $"{c.ConsentType} · {c.Status}"
                    + (string.IsNullOrWhiteSpace(c.Method) ? "" : $" · {c.Method}")
                    + (string.IsNullOrWhiteSpace(c.SignerName) ? "" : $" · {c.SignerName}")
                    + (string.IsNullOrWhiteSpace(c.CompletedAt) ? "" : $" · {c.CompletedAt}"));
            }
            if (list.Consents.Count == 0)
                ConsentStatusHint = "No consent requests yet on this ticket.";
            else if (pending > 0)
                ConsentStatusHint = $"{list.Consents.Count} consent record(s) · {pending} pending — refreshes automatically when signed.";
            else
                ConsentStatusHint = $"{list.Consents.Count} consent record(s). All complete.";

            if (pending == 0 && string.IsNullOrWhiteSpace(_pendingTerminalConsentId))
                StopConsentPolling();
        }
        catch
        {
            ConsentStatusHint = "Consent API unavailable on this server build.";
        }
    }

    /// <summary>Stop Terminal/QR consent polling (call when leaving the job page).</summary>
    public void StopConsentPolling()
    {
        if (_consentPollTimer is not null)
        {
            _consentPollTimer.Stop();
            _consentPollTimer.Tick -= OnConsentPollTick;
            _consentPollTimer = null;
        }
        _pendingTerminalConsentId = null;
        _consentPollBusy = false;
    }

    private void StartConsentPolling(string? terminalConsentId = null)
    {
        StopConsentPolling();
        _pendingTerminalConsentId = terminalConsentId;
        _consentPollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _consentPollTimer.Tick += OnConsentPollTick;
        _consentPollTimer.Start();
    }

    private async void OnConsentPollTick(object? sender, object e)
    {
        if (_consentPollBusy || string.IsNullOrWhiteSpace(JobId)) return;
        _consentPollBusy = true;
        try
        {
            if (!string.IsNullOrWhiteSpace(_pendingTerminalConsentId))
            {
                try
                {
                    var sync = await _api.SyncTerminalConsentAsync(_pendingTerminalConsentId);
                    var status = sync.Status ?? "";
                    if (status.Equals("signed", StringComparison.OrdinalIgnoreCase)
                        || status.Equals("cancelled", StringComparison.OrdinalIgnoreCase)
                        || status.Equals("expired", StringComparison.OrdinalIgnoreCase)
                        || status.Equals("COMPLETED", StringComparison.OrdinalIgnoreCase))
                    {
                        if (status.Equals("signed", StringComparison.OrdinalIgnoreCase)
                            || status.Equals("COMPLETED", StringComparison.OrdinalIgnoreCase))
                        {
                            Info = "Customer signed on Square Terminal.";
                            ConsentStatusHint = "Terminal signature captured.";
                        }
                        _pendingTerminalConsentId = null;
                    }
                }
                catch
                {
                    // Keep polling; Terminal may still be pending or network blipped.
                }
            }

            await RefreshConsentsCoreAsync();
        }
        finally
        {
            _consentPollBusy = false;
        }
    }

    [RelayCommand]
    private async Task RefreshConsentsAsync() => await RefreshConsentsCoreAsync();

    [RelayCommand]
    private async Task RequestIntakeConsentTerminalAsync() =>
        await RequestConsentAsync("intake", preferTerminal: true);

    [RelayCommand]
    private async Task RequestRepairConsentTerminalAsync() =>
        await RequestConsentAsync("repair_authorisation", preferTerminal: true);

    [RelayCommand]
    private async Task RequestIntakeConsentQrAsync() =>
        await RequestConsentAsync("intake", preferTerminal: false);

    [RelayCommand]
    private async Task RequestRepairConsentQrAsync() =>
        await RequestConsentAsync("repair_authorisation", preferTerminal: false);

    // Keep older command names wired for any leftover XAML bindings.
    [RelayCommand]
    private async Task RequestIntakeConsentAsync() => await RequestConsentAsync("intake", preferTerminal: true);

    [RelayCommand]
    private async Task RequestRepairConsentAsync() => await RequestConsentAsync("repair_authorisation", preferTerminal: true);

    private async Task RequestConsentAsync(string consentType, bool preferTerminal)
    {
        try
        {
            Error = null;
            ConsentQrNoteVisibility = Visibility.Collapsed;

            if (preferTerminal)
            {
                string? deviceId = null;
                try
                {
                    var square = await _api.GetSquareStatusAsync();
                    deviceId = square.Devices
                        .Where(d =>
                            !string.IsNullOrWhiteSpace(d.Id)
                            && !d.Id.StartsWith("code_", StringComparison.OrdinalIgnoreCase)
                            && (string.IsNullOrWhiteSpace(d.Status)
                                || d.Status.Equals("paired", StringComparison.OrdinalIgnoreCase)))
                        .Select(d => d.Id)
                        .FirstOrDefault();
                }
                catch
                {
                    // Square status optional — server will fall back to QR if Terminal is unavailable.
                }

                var result = await _api.RequestTerminalConsentAsync(
                    JobId,
                    consentType,
                    deviceId: deviceId,
                    deviceCategory: Bundle?.Job.DeviceType);

                if (string.Equals(result.Mode, "square_terminal", StringComparison.OrdinalIgnoreCase))
                {
                    ConsentSigningUrl = "";
                    ConsentStatusHint =
                        "Sent to Square Terminal. Waiting for the customer to sign — this list updates automatically.";
                    Info = "Consent sent to Square Terminal.";
                    await RefreshConsentsCoreAsync();
                    StartConsentPolling(result.ConsentId);
                    return;
                }

                // QR fallback — ordinary intake still works without Square.
                if (!string.IsNullOrWhiteSpace(result.SigningToken))
                {
                    ConsentSigningUrl = _api.ConsentSigningPageUrl(result.SigningToken);
                    ConsentQrNoteVisibility = Visibility.Visible;
                }
                ConsentStatusHint = string.IsNullOrWhiteSpace(result.Reason)
                    ? "Terminal unavailable. Ask the customer to open the signing link."
                    : result.Reason;
                Info = "Using QR / web signing (Terminal unavailable).";
                await RefreshConsentsCoreAsync();
                StartConsentPolling();
                return;
            }

            var created = await _api.CreateJobConsentAsync(
                JobId,
                consentType,
                method: "qr_web",
                deviceCategory: Bundle?.Job.DeviceType);
            ConsentSigningUrl = _api.ConsentSigningPageUrl(created.SigningToken);
            ConsentQrNoteVisibility = Visibility.Visible;
            ConsentStatusHint =
                "Ask the customer to open the signing link. On-screen QR image comes next; use the URL for now.";
            Info = "QR / web consent request created.";
            await RefreshConsentsCoreAsync();
            StartConsentPolling();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task SaveNoteAsync()
    {
        try
        {
            await _api.AddNoteAsync(JobId, NoteText);
            NoteText = "";
            Info = _api.IsOnline ? "Note saved." : "Note queued offline — it will sync when the server answers.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task UploadPhotoFromPathAsync(string path, string kind = "intake")
    {
        try
        {
            await _api.UploadJobPhotoAsync(JobId, path, kind);
            Info = kind.StartsWith("handover", StringComparison.OrdinalIgnoreCase)
                ? "Handover photo attached."
                : "Intake photo attached.";
            await LoadAsync();
        }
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
        await ScanPartInternalAsync(ScanBarcode.Trim());
    }

    [RelayCommand]
    private async Task SearchPartsAsync()
    {
        Error = null;
        try
        {
            var q = PartSearchQuery.Trim();
            if (string.IsNullOrWhiteSpace(q))
            {
                Error = "Type a part name, SKU, or model to find sell prices.";
                return;
            }
            var response = await _api.BrowseInventoryAsync(q);
            PartSearchResults.Clear();
            foreach (var part in response.Parts) PartSearchResults.Add(part);
            Info = PartSearchResults.Count == 0
                ? "No parts matched — add stock under Inventory, or try another search."
                : $"Found {PartSearchResults.Count} part(s). Tap Add to put one on the quote.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task AttachSearchedPartAsync(InventoryPartDto? part)
    {
        if (part is null) return;
        var code = string.IsNullOrWhiteSpace(part.Barcode) ? part.Sku : part.Barcode;
        await ScanPartInternalAsync(code);
    }

    private async Task ScanPartInternalAsync(string barcode, string? presetId = null, long? authorisedLabourCents = null)
    {
        if (string.IsNullOrWhiteSpace(barcode))
        {
            Error = "Scan or type a part barcode.";
            return;
        }
        try
        {
            Error = null;
            await _api.ScanQuoteAsync(JobId, barcode, presetId, authorisedLabourCents);
            ClearLabourChooser();
            try
            {
                var conflicts = await _api.GetPartConflictsAsync(barcode, Bundle?.Job.Model);
                ConflictText = conflicts.Warnings.Count == 0
                    ? ""
                    : string.Join(" ", conflicts.Warnings);
                if (conflicts.Warnings.Count > 0) SoundCues.Alert();
            }
            catch { ConflictText = ""; }
            ScanBarcode = "";
            Info = authorisedLabourCents is not null
                ? "Part added with authorised labour."
                : presetId is not null
                    ? "Part and labour added from the repair service."
                    : "Part added. Labour sits after the parts.";
            await LoadAsync();
        }
        catch (QuoteLabourRequiredException ex)
        {
            PendingLabourBarcode = string.IsNullOrWhiteSpace(ex.Barcode) ? barcode : ex.Barcode;
            LabourChoices.Clear();
            foreach (var choice in ex.Choices) LabourChoices.Add(choice);
            if (LabourChoices.Count == 0)
            {
                foreach (var preset in Presets)
                {
                    LabourChoices.Add(new LabourChoiceDto
                    {
                        Id = preset.Id,
                        RepairType = preset.RepairType,
                        DeviceModel = preset.DeviceModel,
                        LabourCents = preset.LabourCents,
                        EstimatedMinutes = preset.EstimatedMinutes
                    });
                }
            }
            ShowLabourChooser = true;
            Error = ex.Message;
            Info = "Choose the repair service, or enter an authorised labour amount.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task ChooseLabourAsync(LabourChoiceDto? choice)
    {
        if (choice is null || string.IsNullOrWhiteSpace(PendingLabourBarcode)) return;
        await ScanPartInternalAsync(PendingLabourBarcode, choice.Id);
    }

    [RelayCommand] private async Task UseAuthorisedLabourAsync()
    {
        if (string.IsNullOrWhiteSpace(PendingLabourBarcode)) return;
        try
        {
            var cents = ParseDollarsToCents(AuthorisedLabourAmount);
            if (cents < 0) throw new InvalidOperationException("Enter authorised labour as dollars, e.g. 85.00.");
            await ScanPartInternalAsync(PendingLabourBarcode, authorisedLabourCents: cents);
            AuthorisedLabourAmount = "";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private void CancelLabourChooser() => ClearLabourChooser();

    private void ClearLabourChooser()
    {
        ShowLabourChooser = false;
        PendingLabourBarcode = "";
        LabourChoices.Clear();
        AuthorisedLabourAmount = "";
    }

    [RelayCommand] private async Task RemoveQuoteLineAsync(QuoteLineDto? line)
    {
        if (line is null) return;
        try
        {
            await _api.RemoveQuoteLineAsync(JobId, line.Id);
            Info = $"Removed {line.Description}.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task BumpQuoteQtyAsync(QuoteLineDto? line)
    {
        if (line is null) return;
        try
        {
            await _api.SetQuoteLineQtyAsync(JobId, line.Id, line.Qty + 1);
            Info = $"Qty for {line.Description} is now {line.Qty + 1}.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task AddDiscountAsync()
    {
        try
        {
            var cents = ParseDollarsToCents(DiscountAmount);
            if (cents <= 0) throw new InvalidOperationException("Enter the discount as dollars, e.g. 20.00.");
            await _api.AddQuoteDiscountAsync(JobId, string.IsNullOrWhiteSpace(DiscountDescription) ? "Discount" : DiscountDescription.Trim(), cents);
            DiscountAmount = "";
            Info = "Discount added to the draft quote.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private async Task EnsureQuoteIssuedForDeliveryAsync()
    {
        if (!QuoteIsDraft) return;
        await _api.IssueQuoteAsync(JobId);
        await LoadAsync();
    }

    [RelayCommand] private async Task IssueQuoteAsync()
    {
        try
        {
            await _api.IssueQuoteAsync(JobId);
            Info = "Quote issued — choose print, PDF, SMS, email, or customer display.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task DeliverQuotePrintAsync()
    {
        try
        {
            await EnsureQuoteIssuedForDeliveryAsync();
            await _api.EnqueuePrintAsync("a4", $"/api/jobs/{Uri.EscapeDataString(JobId)}/quote.pdf", "Quote PDF", JobId);
            Info = QuoteIsDraft ? "Quote issued and PDF queued for print." : "Quote PDF queued for print on this workstation.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task DeliverQuotePdfAsync()
    {
        try
        {
            await EnsureQuoteIssuedForDeliveryAsync();
            var bytes = await _api.DownloadBytesAsync($"/api/jobs/{Uri.EscapeDataString(JobId)}/quote.pdf");
            var path = Path.Combine(Path.GetTempPath(), $"quote-{JobId}.pdf");
            await File.WriteAllBytesAsync(path, bytes);
            await Launcher.LaunchUriAsync(new Uri(path));
            Info = "Quote PDF opened from the server.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task DeliverQuoteSmsAsync()
    {
        try
        {
            await EnsureQuoteIssuedForDeliveryAsync();
            var sms = await _api.SendJobSmsAsync(JobId, "quote");
            Info = sms.Duplicate ? "Quote SMS already sent." : $"SMS {sms.Status}: {sms.Body}";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task DeliverQuoteEmailAsync()
    {
        try
        {
            await EnsureQuoteIssuedForDeliveryAsync();
            await _api.SendQuoteEmailAsync(JobId, "quote");
            Info = "Quote email sent via the configured provider (see delivery status in comms log).";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task DeliverQuoteDisplayAsync() => await CustomerDisplayAsync();

    [RelayCommand] private async Task ApproveQuoteAsync()
    {
        try
        {
            await _api.RecordQuoteAcceptanceAsync(JobId, new { method = "staff", customerName = CustomerName });
            try { await _api.QuoteVersionApproveAsync(JobId, "staff", CustomerName); } catch { /* older servers */ }
            await _api.ApproveQuoteAsync(JobId);
            Info = "Quote approved (version logged) and stock reserved.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task DeclineQuoteAsync()
    {
        try { await _api.DeclineQuoteAsync(JobId); Info = "Quote declined. The diagnostic fee stays payable."; await LoadAsync(); }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task RecordVerbalAcceptAsync()
    {
        try
        {
            await _api.RecordQuoteAcceptanceAsync(JobId, new { method = "verbal", customerName = CustomerName });
            Info = "Verbal acceptance recorded. Use Approve to reserve stock and create the invoice.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task QuotePdfAsync()
    {
        try
        {
            await _api.EnqueuePrintAsync("a4", $"/api/jobs/{Uri.EscapeDataString(JobId)}/quote.pdf", "Quote PDF", JobId);
            Info = "Quote PDF queued for print on this workstation.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task SmsQuoteAsync()
    {
        try
        {
            var sms = await _api.SendJobSmsAsync(JobId, "quote");
            Info = sms.Duplicate ? "Quote SMS already sent." : $"SMS {sms.Status}: {sms.Body}";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task QuoteEmailAsync()
    {
        try
        {
            await _api.SendQuoteEmailAsync(JobId, "quote");
            Info = "Quote email recorded (simulated until an email provider is configured).";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task LoadQuoteOptionsAsync()
    {
        QuoteOptions.Clear();
        var quoteId = Bundle?.Quote?.Id;
        if (string.IsNullOrWhiteSpace(quoteId)) return;
        try
        {
            var options = await _api.GetQuoteOptionsAsync(quoteId);
            foreach (var opt in options.Options) QuoteOptions.Add(opt);
        }
        catch { /* optional until server update */ }
    }

    [RelayCommand]
    private async Task SeedQuoteOptionsAsync()
    {
        Error = null;
        try
        {
            if (!QuotePricingService.CanMutateQuotePricing(Bundle?.Quote?.Status))
                throw new InvalidOperationException("This quote’s pricing is locked. Create a revised draft to re-seed options.");
            var catalogue = await _api.GetRepairCatalogueAsync();
            var serviceMatch = QuotePricingService.MatchRepairService(catalogue.Services, Bundle?.Job.Fault);
            if (!serviceMatch.IsUnambiguous || serviceMatch.Item is null)
                throw new InvalidOperationException(serviceMatch.Hint
                    ?? "Choose a repair service that matches this fault before seeding quality options.");
            var brand = Bundle?.Job.Brand ?? Bundle?.Job.Make ?? "";
            var model = Bundle?.Job.Model ?? "";
            if (string.IsNullOrWhiteSpace(brand) || string.IsNullOrWhiteSpace(model))
                throw new InvalidOperationException("Brand and model are required to seed quality options.");
            await _api.SeedQuoteOptionsAsync(JobId, serviceMatch.Item.Id, brand, model);
            Info = $"Quality options seeded for “{serviceMatch.Item.Name}”.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task SelectQuoteOptionAsync(QuoteOptionDto option)
    {
        try
        {
            await _api.SelectQuoteOptionAsync(option.Id);
            Info = $"Selected {option.Label}. Lines updated for this draft/issued quote.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private static long ParseDollarsToCents(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return -1;
        var text = raw.Trim().Replace("$", "", StringComparison.Ordinal).Replace("A", "", StringComparison.OrdinalIgnoreCase);
        if (!decimal.TryParse(text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var dollars)
            && !decimal.TryParse(text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.CurrentCulture, out dollars))
            return -1;
        return (long)Math.Round(dollars * 100m, MidpointRounding.AwayFromZero);
    }

    [RelayCommand] private async Task AdvanceStatusAsync(string? status)
    {
        if (string.IsNullOrWhiteSpace(status)) return;
        try
        {
            await _api.ChangeJobStatusAsync(JobId, status);
            Info = $"Moved to {TicketLabels.Status(status)}.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task StartDiagnosingAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(Bundle?.Job.TermsDeliveredAt))
                await _api.DeliverTermsAsync(JobId);
            await _api.ChangeJobStatusAsync(JobId, "diagnosing");
            Info = "Diagnosing started.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task SavePriorityAsync()
    {
        try
        {
            await _api.SetJobPriorityAsync(JobId, Priority is "urgent" or "same_day" ? Priority : "normal");
            Info = "Priority updated.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task SavePromiseAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(PromisedOn)) throw new InvalidOperationException("Enter a promise date (yyyy-mm-dd).");
            await _api.SetPromiseAsync(JobId, PromisedOn.Trim());
            Info = "Promise date saved.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task DiagnosticPayAsync()
    {
        try
        {
            long feeCents = await ResolveDiagnosticFeeCentsAsync();
            await _api.DiagnosticPayAsync(JobId, feeCents);
            Info = $"Diagnostic payment saved ({Money.Aud(feeCents)}).";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private async Task<long> ResolveDiagnosticFeeCentsAsync()
    {
        try
        {
            var settings = await _api.GetSettingsAsync();
            if (settings.Diagnostic?.FeeCents > 0) return settings.Diagnostic.FeeCents;
        }
        catch { /* fall through */ }
        return 3000;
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

    [RelayCommand]
    private async Task StartTimerAsync()
    {
        try
        {
            var timer = await _api.StartTimerAsync(JobId);
            ActiveTimerId = timer.Id;
            Info = "Bench timer started.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task PauseTimerAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(ActiveTimerId)) throw new InvalidOperationException("Start a timer first.");
            await _api.TimerActionAsync(ActiveTimerId, "pause");
            Info = "Timer paused.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ResumeTimerAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(ActiveTimerId)) throw new InvalidOperationException("No paused timer.");
            await _api.TimerActionAsync(ActiveTimerId, "resume");
            Info = "Timer resumed.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task StopTimerAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(ActiveTimerId)) throw new InvalidOperationException("No active timer.");
            await _api.TimerActionAsync(ActiveTimerId, "stop");
            Info = "Timer stopped.";
            ActiveTimerId = "";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task LinkFamilyVisitAsync()
    {
        try
        {
            if (Bundle?.Customer?.Id is null) throw new InvalidOperationException("Load the ticket first.");
            await _api.AttachFamilyVisitAsync(JobId, Bundle.Customer.Id, Bundle.Job.FamilyVisitId, "Family visit");
            Info = "Linked to a multi-device / family visit.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ReceiveOpenOrderAsync(JobSupplierOrderDto? order)
    {
        try
        {
            if (order is null) throw new InvalidOperationException("Pick a supplier order.");
            var left = Math.Max(1, order.Qty - order.QtyReceived);
            await _api.ReceiveSupplierOrderAsync(order.Id, left);
            Info = $"Received {left} for {order.PartName ?? "part"}.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task ReadyAsync()
    {
        try { await _api.MarkReadyAsync(JobId); Info = "Ready for pickup."; await LoadAsync(); }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task SmsReadyAsync()
    {
        try
        {
            try { await _api.MarkReadyAsync(JobId); } catch { /* already ready is fine for SMS */ }
            var sms = await _api.SendJobSmsAsync(JobId, "ready");
            Info = sms.Duplicate ? "Ready SMS already sent." : $"SMS {sms.Status}: {sms.Body}";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task SavePartsEtaAsync()
    {
        try
        {
            await _api.SetPartsEtaAsync(JobId, PartsEta.Trim(), PartsEtaNote.Trim());
            Info = "Parts ETA saved on the ticket.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task WarrantyAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(WarrantyIssue)) throw new InvalidOperationException("Describe the warranty issue.");
            await _api.CreateWarrantyAsync(JobId, WarrantyIssue.Trim());
            WarrantyIssue = "";
            Info = "Warranty claim opened from this job.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task ReopenWarrantyAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(WarrantyIssue)) throw new InvalidOperationException("Describe the warranty issue.");
            var job = await _api.ReopenWarrantyAsync(JobId, WarrantyIssue.Trim());
            WarrantyIssue = "";
            Info = $"Warranty ticket {job.Number} opened.";
            JobId = job.Id;
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task TakeDepositAsync()
    {
        try
        {
            if (!decimal.TryParse(DepositAmount.Trim(), out var dollars) || dollars <= 0)
                throw new InvalidOperationException("Enter a deposit amount in dollars.");
            var cents = (long)Math.Round(dollars * 100m);
            var method = DepositMethod is "card" or "transfer" or "square" ? DepositMethod : "cash";
            await _api.TakeDepositAsync(JobId, cents, method);
            Info = $"Deposit A${dollars:0.00} recorded ({method}).";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task ConfirmPendingDepositAsync(PaymentDto? payment)
    {
        try
        {
            if (payment is null || string.IsNullOrWhiteSpace(payment.Id))
                throw new InvalidOperationException("Pick a pending payment.");
            if (!payment.IsPending)
                throw new InvalidOperationException("Only pending deposits can be confirmed.");
            await _api.ConfirmPendingDepositAsync(payment.Id);
            Info = $"Confirmed {payment.DisplayLine}.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task SmsEtaAsync()
    {
        try
        {
            var sms = await _api.SendJobSmsAsync(JobId, "eta_update");
            Info = sms.Duplicate ? "ETA SMS already sent for this update." : $"SMS {sms.Status}: {sms.Body}";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task SmsPartsDelayAsync()
    {
        try
        {
            var sms = await _api.SendJobSmsAsync(JobId, "parts_delay");
            Info = sms.Duplicate ? "Parts delay SMS already sent." : $"SMS {sms.Status}: {sms.Body}";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task OrderPartsAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(PartsOrderDescription))
                throw new InvalidOperationException("Describe the part to order.");
            await _api.OrderPartsAsync(JobId, PartsOrderDescription.Trim(), string.IsNullOrWhiteSpace(PartsOrderSku) ? null : PartsOrderSku.Trim(), null, string.IsNullOrWhiteSpace(PartsOrderEta) ? null : PartsOrderEta.Trim());
            PartsOrderDescription = "";
            Info = "Parts order created and ticket moved to awaiting parts.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task PrintTrayLabelAsync()
    {
        try
        {
            await _api.EnqueuePrintAsync("label", $"/api/jobs/{Uri.EscapeDataString(JobId)}/label.pdf", "Tray / job label", JobId);
            Info = "Tray/job label queued.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task PrintLabelAsync()
    {
        try
        {
            await _api.EnqueuePrintAsync("label", $"/api/jobs/{Uri.EscapeDataString(JobId)}/label.pdf", $"Job label", JobId);
            Info = "Job label queued — retries if the Brother is offline.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task PrintTestLabelAsync()
    {
        try
        {
            await _api.EnqueuePrintAsync("label", $"/api/jobs/{Uri.EscapeDataString(JobId)}/test-label.pdf", "Test label", JobId);
            Info = "Test label queued.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task InvoicePdfAsync()
    {
        try
        {
            await _api.EnqueuePrintAsync("invoice", $"/api/jobs/{Uri.EscapeDataString(JobId)}/invoice.pdf", "Invoice PDF", JobId);
            Info = "Invoice PDF queued for print.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task ReceiptPdfAsync()
    {
        try
        {
            await _api.EnqueuePrintAsync("receipt", $"/api/jobs/{Uri.EscapeDataString(JobId)}/receipt.pdf", "Receipt PDF", JobId);
            Info = "Receipt PDF queued for print.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task StatusLinkAsync()
    {
        try
        {
            var link = await _api.CreateStatusLinkAsync(JobId);
            StatusLinkText = link.Url;
            Info = "Customer status link ready (no prices).";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task CustomerPortalAsync()
    {
        try
        {
            var portal = await _api.CreateCustomerPortalAsync(JobId);
            PortalUrl = portal.Url;
            Info = "Customer portal ready — approve quote + confirm deposit on their phone.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task CustomerDisplayAsync()
    {
        try
        {
            var display = await _api.CreateCustomerDisplayAsync(JobId);
            CustomerDisplayUrl = display.Url;
            Info = $"Customer display open · expires in ~{Math.Max(1, display.TtlSeconds / 60)} min (quote, totals, payment, terms).";
            if (Uri.TryCreate(display.Url, UriKind.Absolute, out var uri))
            {
                try { await Launcher.LaunchUriAsync(uri); }
                catch { /* URL still shown for tablet QR / copy */ }
            }
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ClearCustomerDisplayAsync()
    {
        try
        {
            await _api.ClearCustomerDisplayAsync(JobId);
            CustomerDisplayUrl = "";
            Info = "Customer display cleared.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task LadderOptOutAsync()
    {
        try
        {
            await _api.SetLadderOptOutAsync(JobId, true);
            Info = "Uncollected ladder SMS opted out for this ticket.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task ReissueQuoteAsync()
    {
        try
        {
            await _api.ReissueQuoteAsync(JobId);
            Info = "Quote reissued with current part prices.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand] private async Task ApplyPresetAsync()
    {
        if (string.IsNullOrWhiteSpace(SelectedPresetId))
        {
            Error = "Pick a fault preset.";
            return;
        }
        if (string.IsNullOrWhiteSpace(ScanBarcode))
        {
            Error = "Scan the part for that repair.";
            return;
        }
        await ScanPartInternalAsync(ScanBarcode.Trim(), SelectedPresetId);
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

    public async Task SaveJobSignatureAsync(string document, string imageDataUrl, string signerName)
    {
        Error = null;
        try
        {
            await _api.SaveJobSignatureAsync(JobId, document, signerName.Trim(), imageDataUrl);
            Info = $"{document} signature saved.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task QuoteApproveLinkAsync()
    {
        try
        {
            var link = await _api.SigningLinkAsync(JobId, "quote");
            Info = link.LocalOnly ? $"Quote approve link (local): {link.Url}" : $"Send to customer: {link.Url}";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ConvertToTicketAsync()
    {
        try
        {
            long? deposit = null;
            if (!string.IsNullOrWhiteSpace(ConvertDeposit) && decimal.TryParse(ConvertDeposit, out var dollars))
                deposit = (long)Math.Round(dollars * 100m);
            await _api.ConvertQuoteToTicketAsync(JobId, deposit, DepositMethod);
            Info = "Converted to a floor ticket.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SeedChecklistAsync()
    {
        try
        {
            await _api.SeedChecksAsync(JobId, ChecklistTemplateKey.Trim());
            Info = $"Loaded {ChecklistTemplateKey} checklist.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task AddChecklistItemAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(NewCheckLabel)) throw new InvalidOperationException("Enter a checklist item.");
            await _api.AddCheckAsync(JobId, NewCheckLabel.Trim());
            NewCheckLabel = "";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task SetCheckAsync(string checkId, string result)
    {
        try { await _api.RecordCheckAsync(JobId, checkId, result); await LoadAsync(); }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task ToggleCheckAsync(string checkId, bool done)
    {
        await SetCheckAsync(checkId, done ? "pass" : "fail");
    }

    [RelayCommand]
    private async Task CheckInPackAsync()
    {
        try
        {
            await _api.CheckInPackAsync(JobId);
            await _api.EnqueuePrintAsync("label", $"/api/jobs/{Uri.EscapeDataString(JobId)}/label.pdf", "Job label", JobId);
            Info = "Check-in pack: terms + SMS + label queued.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ApplyQuoteTemplateAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedQuoteTemplateId))
                throw new InvalidOperationException("Pick a quote template.");
            if (!QuotePricingService.CanMutateQuotePricing(Bundle?.Quote?.Status))
                throw new InvalidOperationException("This quote’s pricing is locked. Create a revised draft before applying a template.");
            await _api.ApplyQuoteTemplateAsync(JobId, SelectedQuoteTemplateId!);
            Info = "Template applied — review lines, then Issue and Print.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveBenchStickyAsync()
    {
        try
        {
            await _api.SetBenchStickyAsync(JobId, BenchSticky);
            Info = "Bench sticky saved.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveWarrantyDaysAsync()
    {
        try
        {
            if (!int.TryParse(WarrantyDaysText, out var days) || days <= 0)
                throw new InvalidOperationException("Enter warranty days.");
            await _api.SetWarrantyDaysAsync(JobId, days);
            Info = $"Warranty set to {days} days.";
            await LoadAsync();
        }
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
    [ObservableProperty] private string keepId = "";
    [ObservableProperty] private string mergeId = "";
    [ObservableProperty] private string selectedCustomerId = "";
    [ObservableProperty] private string loyaltySummary = "Select a customer to see loyalty / store credit.";
    [ObservableProperty] private string creditAmount = "10.00";
    [ObservableProperty] private string loyaltyPointsAdjust = "100";
    [ObservableProperty] private string? info;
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

    public async Task SelectCustomerAsync(string customerId)
    {
        SelectedCustomerId = customerId;
        try
        {
            var loyalty = await _api.GetCustomerLoyaltyAsync(customerId);
            LoyaltySummary =
                $"{loyalty.Name} · loyalty {loyalty.LoyaltyPoints} pts · store credit {Money.Aud(loyalty.StoreCreditCents)}";
        }
        catch (Exception ex)
        {
            LoyaltySummary = ex.Message;
            Error = ex.Message;
        }
    }

    [RelayCommand]
    private async Task IssueCreditAsync()
    {
        Info = null; Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedCustomerId)) throw new InvalidOperationException("Select a customer.");
            if (!decimal.TryParse(CreditAmount, out var dollars)) throw new InvalidOperationException("Enter credit amount.");
            await _api.IssueStoreCreditAsync(SelectedCustomerId, (long)Math.Round(dollars * 100m), "Counter credit");
            Info = "Store credit issued.";
            await SelectCustomerAsync(SelectedCustomerId);
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task AdjustLoyaltyAsync()
    {
        Info = null; Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedCustomerId)) throw new InvalidOperationException("Select a customer.");
            if (!int.TryParse(LoyaltyPointsAdjust, out var pts)) throw new InvalidOperationException("Enter points.");
            await _api.AdjustLoyaltyAsync(SelectedCustomerId, pts, "Counter adjustment");
            Info = "Loyalty points updated.";
            await SelectCustomerAsync(SelectedCustomerId);
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ConvertLoyaltyAsync()
    {
        Info = null; Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedCustomerId)) throw new InvalidOperationException("Select a customer.");
            if (!int.TryParse(LoyaltyPointsAdjust, out var pts) || pts <= 0)
                throw new InvalidOperationException("Enter positive points to convert (1 pt = 1¢).");
            await _api.ConvertLoyaltyAsync(SelectedCustomerId, pts);
            Info = "Loyalty converted to store credit.";
            await SelectCustomerAsync(SelectedCustomerId);
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task MergeAsync()
    {
        Info = null; Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(KeepId) || string.IsNullOrWhiteSpace(MergeId))
                throw new InvalidOperationException("Paste the keep and merge customer IDs from search.");
            await _api.MergeCustomersAsync(KeepId.Trim(), MergeId.Trim());
            Info = "Customers merged. Jobs and payments moved to the keep record.";
            KeepId = MergeId = "";
            await LoadAsync();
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
    public ObservableCollection<InventoryPartDto> Parts { get; } = new();
    public ObservableCollection<DeadStockPartDto> DeadStock { get; } = new();
    [ObservableProperty] private string query = "";
    [ObservableProperty] private string modelFilter = "";
    [ObservableProperty] private bool lowOnly;
    [ObservableProperty] private string newSku = "";
    [ObservableProperty] private string newBarcode = "";
    [ObservableProperty] private string newName = "";
    [ObservableProperty] private string newModels = "";
    [ObservableProperty] private string newCost = "0";
    [ObservableProperty] private string newMarkup = "";
    [ObservableProperty] private string newSell = "";
    [ObservableProperty] private string newBin = "";
    [ObservableProperty] private string newReorder = "2";
    [ObservableProperty] private string newSupplier = "";
    [ObservableProperty] private string? newLocationId;
    [ObservableProperty] private string? editingPartId;
    public ObservableCollection<StorageLocationDto> Locations { get; } = new();
    [ObservableProperty] private string? stocktakeSessionId;
    [ObservableProperty] private string stocktakePartId = "";
    [ObservableProperty] private string stocktakeQty = "0";
    [ObservableProperty] private string stocktakeInfo = "";
    [ObservableProperty] private Visibility stocktakeVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility deadStockVisibility = Visibility.Collapsed;
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;

    partial void OnLowOnlyChanged(bool value) => _ = LoadAsync();

    [RelayCommand]
    private async Task LoadAsync()
    {
        Error = null;
        try
        {
            var result = await _api.BrowseInventoryAsync(
                string.IsNullOrWhiteSpace(Query) ? null : Query,
                string.IsNullOrWhiteSpace(ModelFilter) ? null : ModelFilter,
                LowOnly);
            Parts.Clear();
            foreach (var p in result.Parts) Parts.Add(p);
            try
            {
                var locs = await _api.GetStorageLocationsAsync();
                Locations.Clear();
                foreach (var loc in locs.Locations) Locations.Add(loc);
            }
            catch
            {
                // Older servers may not expose storage locations yet.
            }
            var active = await _api.GetActiveStocktakeAsync();
            if (active.Session is not null)
            {
                StocktakeSessionId = active.Session.Id;
                StocktakeVisibility = Visibility.Visible;
                var counted = active.Session.Parts.Count(p => p.CountedQty != null);
                StocktakeInfo = $"Session {active.Session.Id[..8]}… · {counted}/{active.Session.Parts.Count} counted";
            }
            else
            {
                StocktakeSessionId = null;
                StocktakeVisibility = Visibility.Collapsed;
            }
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public void LoadIntoForm(InventoryPartDto part)
    {
        EditingPartId = part.Id;
        NewSku = part.Sku;
        NewBarcode = part.Barcode;
        NewName = part.Name;
        NewModels = part.Models;
        NewCost = (part.CostCents / 100m).ToString("0.00");
        NewMarkup = part.PartMarkupBps is null ? "" : (part.PartMarkupBps.Value / 100m).ToString("0.##");
        NewSell = part.ManualSellCents is null ? "" : (part.ManualSellCents.Value / 100m).ToString("0.00");
        NewBin = part.Bin;
        NewReorder = part.ReorderPoint.ToString();
        NewSupplier = part.Supplier;
        NewLocationId = part.LocationId;
        Info = $"Editing {part.Name} · {part.MarkupLabel} · {part.SellLabel}";
    }

    public void ClearForm()
    {
        EditingPartId = null;
        NewSku = NewBarcode = NewName = NewModels = NewMarkup = NewSell = NewBin = NewSupplier = "";
        NewLocationId = null;
        NewCost = "0";
        NewReorder = "2";
        Info = null;
    }

    [RelayCommand]
    private async Task SavePartAsync()
    {
        try
        {
            if (!decimal.TryParse(NewCost, out var costDollars)) throw new InvalidOperationException("Enter buy price in dollars.");
            long? sellCents = null;
            int? partMarkupBps = null;
            if (!string.IsNullOrWhiteSpace(NewSell))
            {
                if (!decimal.TryParse(NewSell, out var sellDollars)) throw new InvalidOperationException("Enter sell price in dollars.");
                sellCents = (long)Math.Round(sellDollars * 100m);
            }
            else if (!string.IsNullOrWhiteSpace(NewMarkup))
            {
                if (!decimal.TryParse(NewMarkup, out var markupPercent) || markupPercent < -100)
                    throw new InvalidOperationException("Enter markup percent, e.g. 50 for 50%.");
                partMarkupBps = (int)Math.Round(markupPercent * 100m);
            }
            var costCents = (long)Math.Round(costDollars * 100m);
            var reorder = int.TryParse(NewReorder, out var rp) ? rp : 0;
            if (string.IsNullOrWhiteSpace(EditingPartId))
            {
                var created = await _api.CreatePartAsync(new
                {
                    sku = string.IsNullOrWhiteSpace(NewSku) ? null : NewSku.Trim(),
                    barcode = string.IsNullOrWhiteSpace(NewBarcode) ? null : NewBarcode.Trim(),
                    name = NewName.Trim(),
                    models = NewModels.Trim(),
                    supplier = NewSupplier.Trim(),
                    costCents,
                    partMarkupBps,
                    manualSellCents = sellCents,
                    bin = NewBin.Trim(),
                    reorderPoint = reorder,
                });
                if (!string.IsNullOrWhiteSpace(created.Id) && !string.IsNullOrWhiteSpace(NewLocationId))
                {
                    try { await _api.AssignPartLocationAsync(created.Id, NewLocationId); }
                    catch { /* optional on older servers */ }
                }
                var sellNote = created.SellCents is null
                    ? ""
                    : $" · sell A${created.SellCents.Value / 100m:0.00}";
                Info = string.IsNullOrWhiteSpace(created.Sku)
                    ? $"Part created{sellNote}."
                    : $"Part created · SKU {created.Sku}{sellNote}";
            }
            else
            {
                await _api.PatchPartAsync(EditingPartId, new
                {
                    costCents,
                    partMarkupBps,
                    manualSellCents = sellCents,
                    bin = NewBin.Trim(),
                    supplier = NewSupplier.Trim(),
                    reorderPoint = reorder,
                });
                try
                {
                    await _api.AssignPartLocationAsync(EditingPartId, string.IsNullOrWhiteSpace(NewLocationId) ? null : NewLocationId);
                }
                catch
                {
                    // Location assign is best-effort when the API is available.
                }
                Info = "Part updated.";
            }
            ClearForm();
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveSupplierAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(NewSupplier)) throw new InvalidOperationException("Enter a supplier name.");
            await _api.SaveSupplierAsync(new { name = NewSupplier.Trim() });
            Info = "Supplier saved.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task ReceiveAsync(string partId, int qty)
    {
        try
        {
            await _api.AdjustStockAsync(partId, "receive", qty, "Counter receive");
            Info = "Stock received.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task CountAsync(string partId, int qty)
    {
        try
        {
            await _api.AdjustStockAsync(partId, "count", qty, "Manual count");
            Info = "Count saved.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task OpenLabelAsync(string partId)
    {
        try
        {
            var bytes = await _api.DownloadBytesAsync($"/api/parts/{Uri.EscapeDataString(partId)}/label.pdf");
            var path = Path.Combine(Path.GetTempPath(), $"part-label-{partId}.pdf");
            await File.WriteAllBytesAsync(path, bytes);
            Info = $"Label saved: {path}";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task StartStocktakeAsync()
    {
        try
        {
            var session = await _api.StartStocktakeAsync();
            StocktakeSessionId = session.Id;
            StocktakeVisibility = Visibility.Visible;
            StocktakeInfo = $"Started · {session.Parts.Count} parts";
            Info = "Stocktake started — enter counts then Apply.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task RecordStocktakeCountAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(StocktakeSessionId)) throw new InvalidOperationException("Start a stocktake first.");
            if (!int.TryParse(StocktakeQty, out var qty)) throw new InvalidOperationException("Enter a whole number count.");
            await _api.RecordStocktakeCountAsync(StocktakeSessionId, StocktakePartId.Trim(), qty);
            Info = "Count recorded.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ApplyStocktakeAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(StocktakeSessionId)) throw new InvalidOperationException("No active stocktake.");
            await _api.ApplyStocktakeAsync(StocktakeSessionId);
            Info = "Stocktake applied.";
            StocktakeSessionId = null;
            StocktakeVisibility = Visibility.Collapsed;
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task LoadDeadStockAsync()
    {
        try
        {
            var report = await _api.GetDeadStockAsync();
            DeadStock.Clear();
            foreach (var row in report.Parts) DeadStock.Add(row);
            DeadStockVisibility = DeadStock.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Info = DeadStock.Count == 0 ? "No dead stock in the last 90 days." : $"{DeadStock.Count} slow movers.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}

public partial class PosViewModel : ObservableObject
{
    private readonly ApiClient _api;
    public PosViewModel(ApiClient api) => _api = api;
    public ObservableCollection<string> Lines { get; } = new();
    public ObservableCollection<string> TradeIns { get; } = new();
    [ObservableProperty] private string barcode = "";
    [ObservableProperty] private string? saleId;
    [ObservableProperty] private string totalText = "Total A$0.00";
    [ObservableProperty] private string tradeName = "";
    [ObservableProperty] private string tradePhone = "";
    [ObservableProperty] private string tradeModel = "";
    [ObservableProperty] private string tradeImei = "";
    [ObservableProperty] private string tradeGrade = "B";
    [ObservableProperty] private string tradePayout = "0";
    [ObservableProperty] private string buyBrand = "Apple";
    [ObservableProperty] private string buyModel = "";
    [ObservableProperty] private string buyStorage = "128GB";
    [ObservableProperty] private string buyGrade = "B";
    [ObservableProperty] private string buyGuide = "400.00";
    [ObservableProperty] private string buybackHint = "Grade guide loads from the server.";
    [ObservableProperty] private string cashRegisterNote = "Till status loads from Settings → Cash register.";
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;
    public ObservableCollection<string> GradeLines { get; } = new();

    [RelayCommand]
    private async Task LoadTradeInsAsync()
    {
        try
        {
            var result = await _api.GetTradeInsAsync();
            TradeIns.Clear();
            foreach (var row in result.TradeIns.Take(12))
                TradeIns.Add($"{row.CustomerName} · {row.Model} · {row.Grade} · {Money.Aud(row.PayoutCents)}");
            try
            {
                var grades = await _api.GetBuybackGradesAsync();
                GradeLines.Clear();
                foreach (var g in grades.Grades) GradeLines.Add(g.DisplayLine);
                BuybackHint = "Pick A–D, enter retail guide $, then Quote payout.";
            }
            catch { /* optional */ }
            await LoadCashRegisterNoteAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private async Task LoadCashRegisterNoteAsync()
    {
        try
        {
            var settings = await _api.GetCashRegisterSettingsAsync();
            var response = await _api.GetCashRegisterSessionAsync();
            if (response.Session?.IsOpen == true)
            {
                CashRegisterNote =
                    $"{response.Session.StatusLine} · Open, cash in/out, and close in Settings → Cash register.";
            }
            else if (settings.Required)
            {
                CashRegisterNote =
                    "Till closed — open in Settings → Cash register before taking cash (required).";
            }
            else
            {
                CashRegisterNote =
                    "Till closed — optional open/close & reconcile in Settings → Cash register.";
            }
        }
        catch
        {
            CashRegisterNote = "Cash register status unavailable — manage the till in Settings when the server supports it.";
        }
    }

    [RelayCommand]
    private async Task QuoteBuybackAsync()
    {
        Info = null; Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(BuyModel)) throw new InvalidOperationException("Enter the model.");
            if (!decimal.TryParse(BuyGuide, out var guide)) throw new InvalidOperationException("Enter retail guide $.");
            var quote = await _api.BuybackQuoteAsync(new
            {
                brand = BuyBrand.Trim(),
                model = BuyModel.Trim(),
                storage = BuyStorage.Trim(),
                grade = BuyGrade.Trim(),
                guideCents = (long)Math.Round(guide * 100m),
                customerName = TradeName.Trim(),
                customerPhone = TradePhone.Trim(),
                imei = TradeImei.Trim(),
                createTradeIn = false,
            });
            TradePayout = (quote.PayoutCents / 100m).ToString("0.00");
            TradeModel = $"{BuyBrand.Trim()} {BuyModel.Trim()} {BuyStorage.Trim()}".Trim();
            TradeGrade = quote.Grade;
            Info = $"{quote.GradeLabel} → suggested payout {quote.PayoutLabel}. Save trade-in to lock it in.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveBuybackAsync()
    {
        Info = null; Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(BuyModel)) throw new InvalidOperationException("Enter the model.");
            if (!decimal.TryParse(BuyGuide, out var guide)) throw new InvalidOperationException("Enter retail guide $.");
            var quote = await _api.BuybackQuoteAsync(new
            {
                brand = BuyBrand.Trim(),
                model = BuyModel.Trim(),
                storage = BuyStorage.Trim(),
                grade = BuyGrade.Trim(),
                guideCents = (long)Math.Round(guide * 100m),
                customerName = string.IsNullOrWhiteSpace(TradeName) ? "Buy-back customer" : TradeName.Trim(),
                customerPhone = TradePhone.Trim(),
                imei = TradeImei.Trim(),
                createTradeIn = true,
            });
            Info = $"Buy-back saved · {quote.PayoutLabel} · {quote.GradeLabel}.";
            TradePayout = (quote.PayoutCents / 100m).ToString("0.00");
            await LoadTradeInsAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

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

    [RelayCommand]
    private async Task SaveTradeInAsync()
    {
        try
        {
            if (!decimal.TryParse(TradePayout, out var dollars)) throw new InvalidOperationException("Enter a payout amount.");
            var cents = (long)Math.Round(dollars * 100m);
            await _api.CreateTradeInAsync(new
            {
                customerName = TradeName.Trim(),
                customerPhone = TradePhone.Trim(),
                model = TradeModel.Trim(),
                imei = TradeImei.Trim(),
                grade = TradeGrade.Trim(),
                payoutCents = cents,
            });
            Info = "Trade-in saved.";
            TradeName = TradePhone = TradeModel = TradeImei = "";
            TradePayout = "0";
            await LoadTradeInsAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}

public partial class PersonRow : ObservableObject
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Email { get; init; } = "";
    public string PinLabel { get; init; } = "";
    public bool IsActive { get; init; } = true;
    [ObservableProperty] private string role = "";
    [ObservableProperty] private int roleIndex;

    public bool IsOwnerRole => string.Equals(Role, "owner", StringComparison.OrdinalIgnoreCase);
    public Visibility RoleEditVisibility => IsOwnerRole ? Visibility.Collapsed : Visibility.Visible;
    public Visibility DeactivateVisibility => !IsOwnerRole && IsActive ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ActivateVisibility => !IsOwnerRole && !IsActive ? Visibility.Visible : Visibility.Collapsed;

    public string RoleBlurb => Role.ToLowerInvariant() switch
    {
        "owner" => "Full access: pricing, people, Square, backups, reports, terms.",
        "admin" => "Run the shop: people, pricing, Square, refunds, labour overrides.",
        "manager" => "Floor lead: reports, refunds, expenses, tickets, till, stock, quotes.",
        "counter" => "Tickets, quotes, payments, POS, stock, handover.",
        "technician" => "Tickets, quotes, inventory view, bench work.",
        "inventory" => "Parts and stock: inventory view, stock adjusts, quotes.",
        "accounts" => "Money desk: reports, expenses, refunds.",
        "trainee" => "Restricted: tickets, quotes, and inventory view only.",
        _ => "",
    };

    public string StatusLabel => IsActive ? "Active" : "Inactive";

    partial void OnRoleChanged(string value)
    {
        OnPropertyChanged(nameof(IsOwnerRole));
        OnPropertyChanged(nameof(RoleEditVisibility));
        OnPropertyChanged(nameof(DeactivateVisibility));
        OnPropertyChanged(nameof(ActivateVisibility));
        OnPropertyChanged(nameof(RoleBlurb));
    }

    public static int IndexForRole(string role) => role.ToLowerInvariant() switch
    {
        "technician" => 1,
        "admin" => 2,
        "manager" => 3,
        "inventory" => 4,
        "accounts" => 5,
        "trainee" => 6,
        _ => 0,
    };

    public static string RoleForIndex(int index) => index switch
    {
        1 => "technician",
        2 => "admin",
        3 => "manager",
        4 => "inventory",
        5 => "accounts",
        6 => "trainee",
        _ => "counter",
    };
}

public partial class PermissionEditRow : ObservableObject
{
  [ObservableProperty] private string permission = "";
    [ObservableProperty] private bool grantExtra;
    [ObservableProperty] private bool denyBase;
    [ObservableProperty] private bool canEdit = true;
}

public partial class ShortcutBindingRow : ObservableObject
{
    public ShortcutAction Action { get; init; }
    public string Label { get; init; } = "";
    public bool Rebindable { get; init; } = true;
    [ObservableProperty] private string effectiveBinding = "";
    [ObservableProperty] private int keyIndex;

    public Visibility EditorVisibility => Rebindable ? Visibility.Visible : Visibility.Collapsed;

    private static readonly string[] Keys = ["F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8"];

    public static int IndexForBinding(string binding)
    {
        var key = binding.Trim();
        for (var i = 0; i < Keys.Length; i++)
        {
            if (string.Equals(Keys[i], key, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return 0;
    }

    public static string BindingForIndex(int index) =>
        index >= 0 && index < Keys.Length ? Keys[index] : Keys[0];
}

public partial class QuotesViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly Dictionary<string, List<string>> _modelsByBrand = new(StringComparer.OrdinalIgnoreCase);
    private List<QuoteDeckItemDto> _allQuotes = new();
    private QuickQuoteResultDto? _lastQuick;

    public QuotesViewModel(ApiClient api) => _api = api;

    public ObservableCollection<QuoteDeckItemDto> Quotes { get; } = new();
    public ObservableCollection<string> Brands { get; } = new();
    public ObservableCollection<string> Models { get; } = new();
    public ObservableCollection<string> DeviceCategories { get; } = new() { "phone", "tablet", "laptop", "desktop" };
    public ObservableCollection<RepairServiceDto> RepairServices { get; } = new();
    public ObservableCollection<PartQualityDto> PartQualities { get; } = new();
    public ObservableCollection<QuickQuoteAltDto> QuickAlternatives { get; } = new();

    [ObservableProperty] private string statusFilter = "active";
    [ObservableProperty] private string searchText = "";
    [ObservableProperty] private string newName = "";
    [ObservableProperty] private string newPhone = "";
    [ObservableProperty] private string? selectedBrand = "Apple";
    [ObservableProperty] private string? selectedModel;
    [ObservableProperty] private string quickCategory = "phone";
    [ObservableProperty] private RepairServiceDto? selectedService;
    [ObservableProperty] private PartQualityDto? selectedQuality;
    [ObservableProperty] private string newFault = "";
    [ObservableProperty] private string expiresDays = "14";
    [ObservableProperty] private string guideHint = "";
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;
    [ObservableProperty] private string mode = "dashboard"; // dashboard | quick | new
    [ObservableProperty] private string statDraft = "0";
    [ObservableProperty] private string statAwaiting = "0";
    [ObservableProperty] private string statAccepted = "0";
    [ObservableProperty] private string statDeclined = "0";
    [ObservableProperty] private string statExpired = "0";
    [ObservableProperty] private string statOutstanding = "A$0.00";
    [ObservableProperty] private string statAcceptance = "—";
    [ObservableProperty] private string quickTotalLabel = "—";
    [ObservableProperty] private string quickBreakdown = "Select device, repair and quality, then calculate.";
    [ObservableProperty] private string quickStockLine = "";
    [ObservableProperty] private string quickResultLine = "";
    [ObservableProperty] private string? lastCreatedJobId;
    [ObservableProperty] private string convertCustomerName = "";
    [ObservableProperty] private string convertCustomerPhone = "";

    public Visibility QuickQuoteVisibility => Mode == "quick" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility NewQuoteVisibility => Mode == "new" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DashboardTableVisibility => Mode == "dashboard" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility BackToDeskVisibility => Mode != "dashboard" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ConvertPanelVisibility =>
        Mode == "quick" && _lastQuick is not null ? Visibility.Visible : Visibility.Collapsed;

    partial void OnModeChanged(string value)
    {
        OnPropertyChanged(nameof(QuickQuoteVisibility));
        OnPropertyChanged(nameof(NewQuoteVisibility));
        OnPropertyChanged(nameof(DashboardTableVisibility));
        OnPropertyChanged(nameof(BackToDeskVisibility));
        OnPropertyChanged(nameof(ConvertPanelVisibility));
    }

    public void ShowQuickQuote()
    {
        Mode = "quick";
        Info = "Quick estimate — no customer, reservation, or ticket until you convert.";
    }

    public void ShowNewQuote()
    {
        Mode = "new";
        Info = "New quote — customer, device, then open the builder to add parts and issue.";
    }

    public void ShowDashboard()
    {
        Mode = "dashboard";
        Info = null;
    }

    public async Task ApplyStatusFilterAsync(string filter)
    {
        StatusFilter = filter;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task LoadCatalogAsync()
    {
        try
        {
            var catalog = await _api.GetDeviceCatalogAsync();
            Brands.Clear();
            _modelsByBrand.Clear();
            foreach (var brand in catalog.Brands)
            {
                Brands.Add(brand.Name);
                _modelsByBrand[brand.Name] = brand.Models.ToList();
            }
            GuideHint = "Typical labour (AUD, part on top): " + string.Join(" · ",
                catalog.RepairGuideAud.Take(4).Select(g => $"{g.Fault} A${g.LabourFrom}–{g.LabourTo}"));
            if (string.IsNullOrWhiteSpace(SelectedBrand) && Brands.Count > 0) SelectedBrand = Brands[0];
            RefreshModelsForBrand();
        }
        catch
        {
            if (Brands.Count == 0)
            {
                Brands.Add("Apple"); Brands.Add("Samsung"); Brands.Add("Google");
                _modelsByBrand["Apple"] = new List<string> { "iPhone 15 Pro", "iPhone 15", "iPhone 14", "iPhone 13" };
                _modelsByBrand["Samsung"] = new List<string> { "Galaxy S24", "Galaxy A55" };
                _modelsByBrand["Google"] = new List<string> { "Pixel 9", "Pixel 8" };
                SelectedBrand = "Apple";
                RefreshModelsForBrand();
            }
        }

        try
        {
            var catalogue = await _api.GetRepairCatalogueAsync();
            RepairServices.Clear();
            foreach (var s in catalogue.Services.Where(s => s.Enabled)) RepairServices.Add(s);
            PartQualities.Clear();
            foreach (var q in catalogue.Qualities.Where(q => q.Enabled)) PartQualities.Add(q);
            SelectedService ??= RepairServices.FirstOrDefault(s => s.Name.Contains("Screen", StringComparison.OrdinalIgnoreCase))
                ?? RepairServices.FirstOrDefault();
            SelectedQuality ??= PartQualities.FirstOrDefault(q => q.Recommended) ?? PartQualities.FirstOrDefault();
            ExpiresDays = catalogue.QuoteValidityDays.ToString();
        }
        catch { /* catalogue optional until server update */ }
    }

    public void RefreshModelsForBrand()
    {
        Models.Clear();
        var brand = SelectedBrand ?? "Apple";
        if (_modelsByBrand.TryGetValue(brand, out var list))
            foreach (var m in list) Models.Add(m);
        if (Models.Count > 0 && (string.IsNullOrWhiteSpace(SelectedModel) || !Models.Contains(SelectedModel)))
            SelectedModel = Models[0];
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        Error = null;
        try
        {
            var deck = await _api.GetQuotesDeckAsync(StatusFilter);
            _allQuotes = deck.Quotes.ToList();
            ApplySearchFilter();
            try
            {
                var stats = await _api.GetQuoteStatsAsync();
                StatDraft = stats.Draft.Count.ToString();
                StatAwaiting = stats.AwaitingApproval.Count.ToString();
                StatAccepted = stats.Accepted.Count.ToString();
                StatDeclined = stats.Declined.Count.ToString();
                StatExpired = stats.Expired.Count.ToString();
                StatOutstanding = Money.Aud(stats.OutstandingValueCents);
                StatAcceptance = stats.AcceptanceRate <= 0 && stats.Accepted.Count + stats.Declined.Count == 0
                    ? "—"
                    : $"{stats.AcceptanceRate:0.#}%";
            }
            catch { /* older servers */ }
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public void ApplySearchFilter()
    {
        Quotes.Clear();
        var q = SearchText.Trim();
        foreach (var row in _allQuotes)
        {
            if (q.Length > 0)
            {
                var hay = $"{row.Number} {row.CustomerName} {row.CustomerPhone} {row.Device} {row.Fault} {row.NextAction}";
                if (hay.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
            }
            Quotes.Add(row);
        }
    }

    [RelayCommand]
    private async Task CreateSoftQuoteAsync()
    {
        Error = null;
        LastCreatedJobId = null;
        try
        {
            if (string.IsNullOrWhiteSpace(NewName)) throw new InvalidOperationException("Enter the customer name.");
            if (string.IsNullOrWhiteSpace(SelectedBrand) || string.IsNullOrWhiteSpace(SelectedModel))
                throw new InvalidOperationException("Pick a brand and model.");
            var fault = string.IsNullOrWhiteSpace(NewFault)
                ? SelectedService?.Name ?? ""
                : NewFault.Trim();
            if (string.IsNullOrWhiteSpace(fault)) throw new InvalidOperationException("Enter a brief description or pick a repair type.");
            int? days = int.TryParse(ExpiresDays, out var d) ? d : 14;
            var deviceType = QuickCategory is "tablet" or "laptop" or "desktop" ? QuickCategory : "phone";
            var created = await _api.CreateSoftQuoteAsync(new
            {
                customer = new { name = NewName.Trim(), phone = NewPhone.Trim() },
                deviceType,
                brand = SelectedBrand!.Trim(),
                model = SelectedModel!.Trim(),
                fault,
                expiresInDays = days,
            });
            if (SelectedService is not null && !string.IsNullOrWhiteSpace(SelectedBrand) && !string.IsNullOrWhiteSpace(SelectedModel))
            {
                try
                {
                    await _api.SeedQuoteOptionsAsync(created.Id, SelectedService.Id, SelectedBrand!, SelectedModel!);
                }
                catch { /* optional until catalogue seeded */ }
            }
            Info = $"Draft {created.Number} saved — opening quote builder."
                + (created.ExpiresOn is null ? "" : $" Expires {created.ExpiresOn}.");
            NewName = NewPhone = NewFault = "";
            Mode = "dashboard";
            LastCreatedJobId = created.Id;
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task CalculateQuickQuoteAsync()
    {
        Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedBrand) || string.IsNullOrWhiteSpace(SelectedModel))
                throw new InvalidOperationException("Pick a brand and model.");
            if (SelectedService is null) throw new InvalidOperationException("Pick a repair type from the catalogue.");
            var result = await _api.QuickQuoteAsync(new
            {
                deviceCategory = QuickCategory,
                brand = SelectedBrand!.Trim(),
                model = SelectedModel!.Trim(),
                serviceId = SelectedService.Id,
                qualityId = SelectedQuality?.Id,
            });
            ApplyQuickResult(result);
            Info = "Estimate ready — convert below without re-entering the device or repair.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private void ApplyQuickResult(QuickQuoteResultDto result)
    {
        _lastQuick = result;
        QuickTotalLabel = Money.Aud(result.Pricing.TotalCents);
        QuickBreakdown =
            $"Part {Money.Aud(result.Pricing.PartSellCents)} · Labour {Money.Aud(result.Pricing.LabourCents)}"
            + (result.Pricing.DiscountCents > 0 ? $" · Discount −{Money.Aud(result.Pricing.DiscountCents)}" : "")
            + $"\nRule: {result.LabourRule} · ~{result.EstimatedMinutes} min";
        QuickStockLine = result.Part is null
            ? "No matching inventory part found — labour only, or add a part on the formal quote."
            : $"Part {result.Part.Name} ({result.Part.Sku}) · stock {result.StockAvailable}"
              + (string.IsNullOrWhiteSpace(result.Part.Bin) ? "" : $" · bin {result.Part.Bin}");
        QuickResultLine = $"{result.Brand} {result.Model} — {result.ServiceName}"
            + (result.Quality is null ? "" : $" · {result.Quality.Name}");
        QuickAlternatives.Clear();
        foreach (var alt in result.Alternatives) QuickAlternatives.Add(alt);
        OnPropertyChanged(nameof(ConvertPanelVisibility));
    }

    public async Task SelectAlternativeAsync(QuickQuoteAltDto alt)
    {
        if (SelectedService is null || string.IsNullOrWhiteSpace(SelectedBrand) || string.IsNullOrWhiteSpace(SelectedModel))
            return;
        try
        {
            SelectedQuality = PartQualities.FirstOrDefault(q => q.Id == alt.QualityId) ?? SelectedQuality;
            var result = await _api.QuickQuoteAsync(new
            {
                deviceCategory = QuickCategory,
                brand = SelectedBrand!.Trim(),
                model = SelectedModel!.Trim(),
                serviceId = SelectedService.Id,
                qualityId = alt.QualityId,
                partId = alt.PartId,
            });
            ApplyQuickResult(result);
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private void ResetQuickQuote()
    {
        _lastQuick = null;
        QuickTotalLabel = "—";
        QuickBreakdown = "Select device, repair and quality, then calculate.";
        QuickStockLine = "";
        QuickResultLine = "";
        QuickAlternatives.Clear();
        Info = null;
    }

    [RelayCommand]
    private async Task CopyQuickEstimateAsync()
    {
        if (_lastQuick is null)
        {
            Error = "Calculate an estimate first.";
            return;
        }
        var text =
            $"{_lastQuick.Brand} {_lastQuick.Model} — {_lastQuick.ServiceName}"
            + (_lastQuick.Quality is null ? "" : $" ({_lastQuick.Quality.Name})")
            + $"\nPart {Money.Aud(_lastQuick.Pricing.PartSellCents)} + labour {Money.Aud(_lastQuick.Pricing.LabourCents)}"
            + $" = {Money.Aud(_lastQuick.Pricing.TotalCents)}"
            + $"\n~{_lastQuick.EstimatedMinutes} min · Workshop OS estimate (not a formal quote)";
        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
        Info = "Estimate copied to clipboard.";
        await Task.CompletedTask;
    }

    [RelayCommand]
    private async Task ConvertQuickToFormalAsync()
    {
        Error = null;
        LastCreatedJobId = null;
        try
        {
            if (_lastQuick is null) throw new InvalidOperationException("Calculate a quick estimate first.");
            var name = string.IsNullOrWhiteSpace(ConvertCustomerName)
                ? (string.IsNullOrWhiteSpace(NewName) ? "Walk-in estimate" : NewName.Trim())
                : ConvertCustomerName.Trim();
            var phone = string.IsNullOrWhiteSpace(ConvertCustomerPhone) ? NewPhone.Trim() : ConvertCustomerPhone.Trim();
            int? days = int.TryParse(ExpiresDays, out var d) ? d : 14;
            var deviceType = QuickCategory is "tablet" or "laptop" or "desktop" ? QuickCategory : "phone";
            var fault = _lastQuick.ServiceName
                + (_lastQuick.Quality is null ? "" : $" — {_lastQuick.Quality.Name}")
                + $" (est. {Money.Aud(_lastQuick.Pricing.TotalCents)})";
            var created = await _api.CreateSoftQuoteAsync(new
            {
                customer = new { name, phone },
                deviceType,
                brand = _lastQuick.Brand,
                model = _lastQuick.Model,
                fault,
                expiresInDays = days,
            });
            if (SelectedService is not null)
            {
                try
                {
                    await _api.SeedQuoteOptionsAsync(created.Id, SelectedService.Id, _lastQuick.Brand, _lastQuick.Model);
                }
                catch { /* optional */ }
            }
            Info = $"Formal quote {created.Number} created from estimate — opening builder.";
            ConvertCustomerName = ConvertCustomerPhone = "";
            Mode = "dashboard";
            LastCreatedJobId = created.Id;
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task PrintQuoteAsync(string jobId)
    {
        try
        {
            await _api.EnqueuePrintAsync("a4", $"/api/jobs/{Uri.EscapeDataString(jobId)}/quote.pdf", "Quote PDF", jobId);
            Info = "Quote PDF queued for print.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task SendQuoteSmsAsync(string jobId)
    {
        try
        {
            var sms = await _api.SendJobSmsAsync(jobId, "quote");
            Info = sms.Duplicate ? "Quote SMS already sent." : $"SMS {sms.Status}.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task SendQuoteEmailAsync(string jobId)
    {
        try
        {
            await _api.SendQuoteEmailAsync(jobId);
            Info = "Quote email queued.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task DuplicateQuoteAsync(string jobId)
    {
        Error = null;
        LastCreatedJobId = null;
        try
        {
            var created = await _api.DuplicateQuoteAsync(jobId);
            Info = $"Duplicated as draft {created.Number}.";
            LastCreatedJobId = created.Id;
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task ArchiveQuoteAsync(string jobId)
    {
        Error = null;
        try
        {
            await _api.ChangeJobStatusAsync(jobId, "cancelled", "Archived from quote desk");
            Info = "Quote archived (ticket cancelled).";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            try
            {
                await _api.DeclineQuoteAsync(jobId);
                Info = "Quote declined / closed.";
                await LoadAsync();
            }
            catch (Exception ex2) { Error = ex2.Message.Length > 0 ? ex2.Message : ex.Message; }
        }
    }

    public async Task IssueQuoteAsync(string jobId)
    {
        try
        {
            await _api.IssueQuoteAsync(jobId);
            Info = "Quote issued — ready to print, SMS, or email.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private static async Task EnsureQuoteIssuedAsync(ApiClient api, string jobId, string? quoteStatus)
    {
        if (string.Equals(quoteStatus, "draft", StringComparison.OrdinalIgnoreCase))
            await api.IssueQuoteAsync(jobId);
    }

    public async Task DeliverQuotePrintAsync(string jobId, string? quoteStatus)
    {
        try
        {
            await EnsureQuoteIssuedAsync(_api, jobId, quoteStatus);
            await _api.EnqueuePrintAsync("a4", $"/api/jobs/{Uri.EscapeDataString(jobId)}/quote.pdf", "Quote PDF", jobId);
            Info = "Quote PDF queued for print.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task DeliverQuotePdfAsync(string jobId, string? quoteStatus)
    {
        try
        {
            await EnsureQuoteIssuedAsync(_api, jobId, quoteStatus);
            var bytes = await _api.DownloadBytesAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/quote.pdf");
            var path = Path.Combine(Path.GetTempPath(), $"quote-{jobId}.pdf");
            await File.WriteAllBytesAsync(path, bytes);
            await Launcher.LaunchUriAsync(new Uri(path));
            Info = "Quote PDF opened.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task DeliverQuoteSmsAsync(string jobId, string? quoteStatus)
    {
        try
        {
            await EnsureQuoteIssuedAsync(_api, jobId, quoteStatus);
            var sms = await _api.SendJobSmsAsync(jobId, "quote");
            Info = sms.Duplicate ? "Quote SMS already sent." : $"SMS {sms.Status}.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task DeliverQuoteEmailAsync(string jobId, string? quoteStatus)
    {
        try
        {
            await EnsureQuoteIssuedAsync(_api, jobId, quoteStatus);
            await _api.SendQuoteEmailAsync(jobId);
            Info = "Quote email queued.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task DeliverQuoteDisplayAsync(string jobId, string? quoteStatus)
    {
        try
        {
            await EnsureQuoteIssuedAsync(_api, jobId, quoteStatus);
            var display = await _api.CreateCustomerDisplayAsync(jobId);
            Info = $"Customer display ready · ~{Math.Max(1, display.TtlSeconds / 60)} min.";
            if (Uri.TryCreate(display.Url, UriKind.Absolute, out var uri))
            {
                try { await Launcher.LaunchUriAsync(uri); }
                catch { /* URL still valid for tablet */ }
            }
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}

public partial class PickupViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly AuthSession _session;

    public PickupViewModel(ApiClient api, AuthSession session)
    {
        _api = api;
        _session = session;
        ApplyPermissions();
    }

    public ObservableCollection<PickupJobDto> Jobs { get; } = new();
    public ObservableCollection<UncollectedStepDto> LadderSteps { get; } = new();
    public ObservableCollection<PickupDeskMatchDto> LookupMatches { get; } = new();
    public ObservableCollection<PickupDeskPartDto> DeskParts { get; } = new();
    public ObservableCollection<string> DeskBlockers { get; } = new();

    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;
    [ObservableProperty] private string ladderHeader = "";
    [ObservableProperty] private string lookupQuery = "";
    [ObservableProperty] private string deskTitle = "";
    [ObservableProperty] private string identityLine = "";
    [ObservableProperty] private string deviceLine = "";
    [ObservableProperty] private string qcLine = "";
    [ObservableProperty] private string moneyLine = "";
    [ObservableProperty] private string warrantyLine = "";
    [ObservableProperty] private string accessoriesLine = "";
    [ObservableProperty] private string signatureLine = "No pickup signature on file yet.";
    [ObservableProperty] private string signatureSignerName = "";
    [ObservableProperty] private bool hasPickupSignature;
    [ObservableProperty] private Visibility signatureCaptureVisibility = Visibility.Collapsed;
    [ObservableProperty] private string collectorName = "";
    [ObservableProperty] private string handoverAccessories = "";
    [ObservableProperty] private string handoverDiscrepancies = "";
    [ObservableProperty] private string depositAmount = "";
    [ObservableProperty] private string depositMethod = "cash";
    [ObservableProperty] private bool balanceAcknowledged;
    [ObservableProperty] private Visibility deskPanelVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility lookupMatchesVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility canRecordHandoverVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility canTakePaymentVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility balanceAcknowledgementVisibility = Visibility.Collapsed;
    [ObservableProperty] private bool handoverEnabled;
    [ObservableProperty] private string handoverGateHint = "";
    [ObservableProperty] private string? activeDeskJobId;
    [ObservableProperty] private long deskDueCents;
    [ObservableProperty] private bool deskCanHandover;

    private string Role => _session.User?.Role ?? "";

    partial void OnBalanceAcknowledgedChanged(bool value) => RefreshHandoverGate();
    partial void OnCollectorNameChanged(string value)
    {
        if (SignatureCaptureVisibility == Visibility.Visible)
            SignatureSignerName = value;
        RefreshHandoverGate();
    }

    private void ApplyPermissions()
    {
        CanRecordHandoverVisibility = RoleAccess.Can(Role, "handover.record") ? Visibility.Visible : Visibility.Collapsed;
        CanTakePaymentVisibility = RoleAccess.Can(Role, "payments.take") ? Visibility.Visible : Visibility.Collapsed;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        Error = null;
        ApplyPermissions();
        try
        {
            var queue = await _api.GetPickupQueueAsync();
            Jobs.Clear();
            foreach (var job in queue.Jobs) Jobs.Add(job);
            Info = Jobs.Count == 0 ? "Nothing waiting for pickup." : $"{Jobs.Count} ready for pickup.";
            try
            {
                var ladder = await _api.GetUncollectedLadderAsync();
                LadderSteps.Clear();
                foreach (var step in ladder.Steps.Where(s => string.IsNullOrWhiteSpace(s.SentAt)))
                    LadderSteps.Add(step);
                var due = LadderSteps.Count(s => s.Due);
                LadderHeader = due > 0
                    ? $"{due} uncollected SMS due (day 3 / 7 / 14)"
                    : LadderSteps.Count == 0 ? "No uncollected ladder steps pending" : $"{LadderSteps.Count} upcoming ladder steps";
            }
            catch { LadderHeader = ""; }
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task LookupDeskAsync()
    {
        Error = null;
        LookupMatches.Clear();
        if (string.IsNullOrWhiteSpace(LookupQuery))
        {
            Error = "Scan or enter ticket #, phone, or customer name.";
            return;
        }
        try
        {
            var desk = await _api.GetPickupDeskAsync(LookupQuery.Trim());
            if (desk.Ambiguous && desk.Matches.Count > 0)
            {
                foreach (var m in desk.Matches) LookupMatches.Add(m);
                LookupMatchesVisibility = Visibility.Visible;
                DeskPanelVisibility = Visibility.Collapsed;
                Info = $"{desk.Matches.Count} ready pickups match — pick one below.";
                return;
            }
            LookupMatchesVisibility = Visibility.Collapsed;
            ApplyDesk(desk);
        }
        catch (Exception ex) { Error = ex.Message; DeskPanelVisibility = Visibility.Collapsed; }
    }

    public async Task SelectDeskMatchAsync(string jobId)
    {
        if (string.IsNullOrWhiteSpace(jobId)) return;
        LookupQuery = jobId;
        await LookupDeskAsync();
    }

    public async Task OpenDeskForJobAsync(string jobId)
    {
        if (string.IsNullOrWhiteSpace(jobId)) return;
        LookupQuery = jobId;
        await LookupDeskAsync();
    }

    private void ApplyDesk(PickupDeskResponseDto desk)
    {
        if (desk.Job is null || desk.Customer is null || desk.Money is null)
        {
            Error = "Pickup desk response was incomplete.";
            DeskPanelVisibility = Visibility.Collapsed;
            return;
        }
        ActiveDeskJobId = desk.Job.Id;
        DeskTitle = $"{desk.Job.Number} · {desk.Customer.Name}";
        IdentityLine = $"{desk.Customer.Name} · {desk.Customer.Phone}" +
            (string.IsNullOrWhiteSpace(desk.Customer.Email) ? "" : $" · {desk.Customer.Email}");
        DeviceLine =
            $"{desk.Job.Brand} {desk.Job.Model}".Trim()
            + (string.IsNullOrWhiteSpace(desk.Job.DeviceType) ? "" : $" · {desk.Job.DeviceType}")
            + (string.IsNullOrWhiteSpace(desk.Job.Imei) ? "" : $" · IMEI {desk.Job.Imei}")
            + (string.IsNullOrWhiteSpace(desk.Job.Tray) ? "" : $" · tray {desk.Job.Tray}")
            + (string.IsNullOrWhiteSpace(desk.Job.Fault) ? "" : $"\nFault: {desk.Job.Fault}");
        QcLine = desk.Qc?.SummaryLine ?? "QC unknown";
        MoneyLine = desk.Money.DueCents <= 0
            ? $"Paid in full · total {Money.Aud(desk.Money.TotalCents)}"
            : $"Balance due {desk.Money.DueLabel} · paid {Money.Aud(desk.Money.PaidCents)} · total {Money.Aud(desk.Money.TotalCents)}";
        WarrantyLine = desk.Warranty is null
            ? ""
            : $"Warranty {desk.Warranty.Summary}"
            + (desk.Warranty.Fitted.Count > 0 ? " · fitted " + string.Join(", ", desk.Warranty.Fitted.Select(f => f.Name)) : "");
        AccessoriesLine = string.IsNullOrWhiteSpace(desk.Job.Accessories)
            ? (string.IsNullOrWhiteSpace(desk.Job.Damage) ? "No accessories / damage notes on intake." : $"Damage noted: {desk.Job.Damage}")
            : desk.Job.Accessories + (string.IsNullOrWhiteSpace(desk.Job.Damage) ? "" : $" · Damage: {desk.Job.Damage}");
        HandoverAccessories = desk.Job.Accessories;
        CollectorName = desk.Customer.Name;
        DepositAmount = desk.Money.DueCents > 0 ? (desk.Money.DueCents / 100m).ToString("0.00") : "";
        BalanceAcknowledged = false;
        BalanceAcknowledgementVisibility = desk.BalanceMustAcknowledge && RoleAccess.Can(Role, "handover.record")
            ? Visibility.Visible
            : Visibility.Collapsed;
        DeskParts.Clear();
        foreach (var p in desk.Parts) DeskParts.Add(p);
        DeskBlockers.Clear();
        foreach (var b in desk.Blockers) DeskBlockers.Add(b);
        HasPickupSignature = desk.PickupSignature is not null;
        SignatureCaptureVisibility = HasPickupSignature ? Visibility.Collapsed : Visibility.Visible;
        SignatureLine = desk.PickupSignature is null
            ? "No pickup signature on file yet."
            : $"Signed by {desk.PickupSignature.SignerName} · {desk.PickupSignature.SignedAt} ({desk.PickupSignature.Method})";
        SignatureSignerName = string.IsNullOrWhiteSpace(CollectorName) ? desk.Customer.Name : CollectorName;
        DeskDueCents = desk.Money.DueCents;
        DeskCanHandover = desk.CanHandover;
        DeskPanelVisibility = Visibility.Visible;
        Info = desk.CanHandover ? "Ready for handover when identity, payment, and signature are complete." : "Resolve blockers before release.";
        RefreshHandoverGate();
    }

    private void RefreshHandoverGate()
    {
        if (!RoleAccess.Can(Role, "handover.record"))
        {
            HandoverEnabled = false;
            HandoverGateHint = "Handover needs counter, manager, or owner permission.";
            return;
        }
        var unpaidBlocked = DeskDueCents > 0 && !BalanceAcknowledged;
        var idMissing = string.IsNullOrWhiteSpace(ActiveDeskJobId);
        var collectorMissing = string.IsNullOrWhiteSpace(CollectorName);
        HandoverEnabled = DeskCanHandover && !unpaidBlocked && !idMissing && !collectorMissing && HasPickupSignature;
        if (!DeskCanHandover)
            HandoverGateHint = DeskBlockers.Count > 0 ? string.Join(" ", DeskBlockers) : "Pickup is blocked.";
        else if (unpaidBlocked)
            HandoverGateHint = "Record payment, or tick authorised release with balance owing.";
        else if (collectorMissing)
            HandoverGateHint = "Enter who is collecting the device.";
        else if (!HasPickupSignature)
            HandoverGateHint = "Capture pickup signature on the pad or open a signing link.";
        else
            HandoverGateHint = HandoverEnabled ? "Ready to complete handover." : "";
    }

    [RelayCommand]
    private async Task TakeDeskDepositAsync()
    {
        if (string.IsNullOrWhiteSpace(ActiveDeskJobId)) return;
        if (!RoleAccess.Can(Role, "payments.take")) { Error = "You cannot take payments with this login."; return; }
        if (!decimal.TryParse(DepositAmount, out var dollars) || dollars <= 0)
        {
            Error = "Enter a deposit amount.";
            return;
        }
        try
        {
            var cents = (long)Math.Round(dollars * 100m);
            await _api.TakeDepositAsync(ActiveDeskJobId, cents, DepositMethod);
            Info = "Payment recorded.";
            await LookupDeskAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task PickupSigningLinkAsync()
    {
        if (string.IsNullOrWhiteSpace(ActiveDeskJobId)) return;
        try
        {
            var link = await _api.SigningLinkAsync(ActiveDeskJobId, "pickup");
            Info = link.LocalOnly ? $"Pickup signing link: {link.Url}" : $"Send customer: {link.Url}";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task SavePickupSignatureAsync(string imageDataUrl, string signerName)
    {
        if (string.IsNullOrWhiteSpace(ActiveDeskJobId)) return;
        Error = null;
        try
        {
            await _api.SaveJobSignatureAsync(ActiveDeskJobId, "pickup", signerName.Trim(), imageDataUrl);
            Info = "Pickup signature saved.";
            await LookupDeskAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task HandoverDeskAsync()
    {
        if (string.IsNullOrWhiteSpace(ActiveDeskJobId)) return;
        if (!RoleAccess.Can(Role, "handover.record")) { Error = "You cannot record handover with this login."; return; }
        if (string.IsNullOrWhiteSpace(CollectorName.Trim()))
        {
            Error = "Enter who is collecting the device.";
            return;
        }
        RefreshHandoverGate();
        if (!HandoverEnabled)
        {
            Error = HandoverGateHint.Length > 0 ? HandoverGateHint : "Handover is blocked.";
            return;
        }
        try
        {
            await _api.HandoverAsync(
                ActiveDeskJobId,
                CollectorName.Trim(),
                HandoverAccessories.Trim(),
                HandoverDiscrepancies.Trim(),
                BalanceAcknowledged);
            Info = "Handed over — device collected.";
            DeskPanelVisibility = Visibility.Collapsed;
            ActiveDeskJobId = null;
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public void SetLookupFromScan(string code) => LookupQuery = code;

    public async Task ContactAsync(string jobId, string kind)
    {
        try
        {
            await _api.RecordPickupContactAsync(jobId, kind);
            Info = kind == "sms" ? "Pickup SMS sent / logged." : $"{kind} logged.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task SendLadderAsync(string stepId)
    {
        try
        {
            await _api.SendUncollectedStepAsync(stepId);
            Info = "Uncollected ladder SMS sent.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task ToggleStorageFeeAsync(string jobId, bool enabled)
    {
        try
        {
            await _api.SetStorageFeeAsync(jobId, enabled);
            Info = enabled ? "Storage fee flagged on ticket." : "Storage fee cleared.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task OwnerDecisionAsync(string jobId, string decision)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(decision))
                throw new InvalidOperationException("Enter the owner review note. Devices are never auto-sold, stripped, or recycled.");
            await _api.OwnerCollectionDecisionAsync(jobId, decision.Trim());
            Info = "Owner review note saved (no automatic ownership transfer).";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}

public partial class HomeViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly AuthSession _session;
    private readonly IAppSettingsStore _settings;
    private DailyHomeDashboardLayout _layout = new();
    private readonly Dictionary<string, bool> _widgetPermitted = new(StringComparer.OrdinalIgnoreCase);

    public HomeViewModel(ApiClient api, AuthSession session, IAppSettingsStore settings)
    {
        _api = api;
        _session = session;
        _settings = settings;
        Greeting = BuildGreeting();
        ReloadLayoutFromSettings();
        ApplyRoleChrome();
    }

    public ObservableCollection<HomeWidgetPrefRow> WidgetCustomizeRows { get; } = new();
    public ObservableCollection<HomeAppointmentDto> Appointments { get; } = new();
    public ObservableCollection<HomeJobDto> DueJobs { get; } = new();
    public ObservableCollection<HomeJobDto> OpenJobs { get; } = new();
    public ObservableCollection<HomeReminderDto> Reminders { get; } = new();
    public ObservableCollection<HomeJobDto> PromiseNudges { get; } = new();
    public ObservableCollection<DaySheetShopDto> DaySheetShops { get; } = new();
    public ObservableCollection<HandoffNoteDto> OpenHandoffs { get; } = new();
    public ObservableCollection<TourStepDto> TourSteps { get; } = new();
    public ObservableCollection<HomeCalendarDayDto> CalendarDays { get; } = new();
    public ObservableCollection<ApprovalRequestDto> PendingApprovals { get; } = new();
    public ObservableCollection<InventoryPartDto> LowStockParts { get; } = new();
    public ObservableCollection<NotificationDto> AttentionNotifications { get; } = new();
    public ObservableCollection<PartsEtaJobDto> PartsEtaJobs { get; } = new();
    public ObservableCollection<ProfitJobRowDto> ProfitJobs { get; } = new();

    [ObservableProperty] private string greeting = "Hello";
    [ObservableProperty] private string subtitle = "Shop floor snapshot";
    [ObservableProperty] private string roleFocus = "";
    [ObservableProperty] private string appointmentsHeader = "";
    [ObservableProperty] private string openHeader = "";
    [ObservableProperty] private string readyHeader = "";
    [ObservableProperty] private string promiseHeader = "";
    [ObservableProperty] private string daySheetHeader = "";
    [ObservableProperty] private string handoffHeader = "";
    [ObservableProperty] private string approvalsHeader = "";
    [ObservableProperty] private string approvalsPermissionMessage = "";
    [ObservableProperty] private string profitHeader = "";
    [ObservableProperty] private string profitPermissionMessage = "";
    [ObservableProperty] private string lowStockHeader = "";
    [ObservableProperty] private string notificationsHeader = "";
    [ObservableProperty] private string partsEtaHeader = "";
    [ObservableProperty] private string counterHubHeader = "";
    [ObservableProperty] private string tourTitle = "";
    [ObservableProperty] private string tourBody = "";
    [ObservableProperty] private int tourIndex;
    [ObservableProperty] private Visibility tourPanelVisibility = Visibility.Collapsed;
    [ObservableProperty] private string? lastConvertedJobId;
    [ObservableProperty] private string selectedCalendarDay = "";
    [ObservableProperty] private string? error;

    [ObservableProperty] private Visibility newTicketVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility newQuoteVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility pickupVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility walkInVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility calendarActionVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility refurbVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility inventoryActionVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility techBoardVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility reportsActionVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility posActionVisibility = Visibility.Collapsed;

    [ObservableProperty] private Visibility floorCardVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility openJobsCardVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility remindersCardVisibility = Visibility.Visible;
    [ObservableProperty] private Visibility promiseSectionVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility daySheetSectionVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility handoffSectionVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility approvalsCardVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility profitCardVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility lowStockCardVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility notificationsCardVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility partsEtaCardVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility counterHubCardVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility customizePanelVisibility = Visibility.Collapsed;
    [ObservableProperty] private string customizeHint = "Hide or reorder widgets. Restricted cards stay off the dashboard and never load data.";

    [ObservableProperty] private int approvalsCardRow;
    [ObservableProperty] private int approvalsCardColumn;
    [ObservableProperty] private int profitCardRow;
    [ObservableProperty] private int profitCardColumn;
    [ObservableProperty] private int lowStockCardRow;
    [ObservableProperty] private int lowStockCardColumn;
    [ObservableProperty] private int notificationsCardRow;
    [ObservableProperty] private int notificationsCardColumn;
    [ObservableProperty] private int partsEtaCardRow;
    [ObservableProperty] private int partsEtaCardColumn;
    [ObservableProperty] private int floorCardRow;
    [ObservableProperty] private int floorCardColumn;
    [ObservableProperty] private int openJobsCardRow;
    [ObservableProperty] private int openJobsCardColumn;
    [ObservableProperty] private int remindersCardRow;
    [ObservableProperty] private int remindersCardColumn;

    private string Role => _session.User?.Role ?? "";
    public string UserRole => Role;

    private void ReloadLayoutFromSettings() =>
        _layout = _settings.GetHomeDashboardLayout(_session.User?.Id);

    private void ApplyRoleChrome()
    {
        var role = Role;
        var r = RoleAccess.Normalize(role);
        RoleFocus = RoleAccess.FocusLabel(role);

        NewTicketVisibility = Vis(RoleAccess.Can(role, "jobs.edit"));
        NewQuoteVisibility = Vis(RoleAccess.Can(role, "quotes.edit"));
        PickupVisibility = Vis(RoleAccess.Can(role, "payments.take") || RoleAccess.Can(role, "handover.record"));
        WalkInVisibility = Vis(RoleAccess.Can(role, "jobs.edit") && r is not "technician" and not "trainee");
        CalendarActionVisibility = Vis(RoleAccess.Can(role, "jobs.edit") || r is "manager" or "owner" or "admin" or "counter");
        RefurbVisibility = Vis(r is "owner" or "admin" or "manager" or "inventory");
        InventoryActionVisibility = Vis(RoleAccess.Can(role, "inventory.view") &&
            (r is "inventory" or "owner" or "manager" or "admin" or "technician"));
        TechBoardVisibility = Vis(r is "technician" or "manager" or "owner" or "admin");
        ReportsActionVisibility = Vis(RoleAccess.Can(role, "reports.view"));
        PosActionVisibility = Vis(RoleAccess.Can(role, "pos.sell"));

        _widgetPermitted[HomeDashboardWidgets.Floor] = r is not "accounts" and not "inventory";
        _widgetPermitted[HomeDashboardWidgets.OpenJobs] = RoleAccess.Can(role, "jobs.edit") || r is "manager" or "owner" or "admin";
        _widgetPermitted[HomeDashboardWidgets.Reminders] = true;
        _widgetPermitted[HomeDashboardWidgets.Approvals] = RoleAccess.CanReviewApprovals(role);
        _widgetPermitted[HomeDashboardWidgets.Profit] = RoleAccess.Can(role, "reports.view");
        _widgetPermitted[HomeDashboardWidgets.LowStock] = RoleAccess.Can(role, "inventory.view") && r is not "accounts";
        _widgetPermitted[HomeDashboardWidgets.Notifications] = true;
        _widgetPermitted[HomeDashboardWidgets.PartsEta] = r is "technician" or "inventory" or "manager" or "owner" or "admin";

        PromiseSectionVisibility = Vis(r is "owner" or "admin" or "manager" or "counter");
        DaySheetSectionVisibility = Vis(r is "owner" or "admin" or "manager");
        HandoffSectionVisibility = Vis(r is "technician" or "manager" or "owner" or "admin");
        CounterHubCardVisibility = Vis(r is "counter" or "manager" or "owner" or "admin");

        ApplyWidgetLayoutAndVisibility();
        RebuildCustomizeRows();
    }

    private bool WidgetHidden(string id) =>
        _layout.Hidden.Any(h => string.Equals(h, id, StringComparison.OrdinalIgnoreCase));

    private bool IsWidgetShown(string id) =>
        _widgetPermitted.TryGetValue(id, out var ok) && ok && !WidgetHidden(id);

    private void ApplyWidgetLayoutAndVisibility()
    {
        ApplyRowSlots(_layout.Row1Order, columnsPerRow: 4, startRow: 0, HomeDashboardWidgets.DefaultRow1);
        ApplyRowSlots(_layout.Row2Order, columnsPerRow: 3, startRow: 0, HomeDashboardWidgets.DefaultRow2);

        FloorCardVisibility = Vis(IsWidgetShown(HomeDashboardWidgets.Floor));
        OpenJobsCardVisibility = Vis(IsWidgetShown(HomeDashboardWidgets.OpenJobs));
        RemindersCardVisibility = Vis(IsWidgetShown(HomeDashboardWidgets.Reminders));
        ApprovalsCardVisibility = Vis(IsWidgetShown(HomeDashboardWidgets.Approvals));
        ProfitCardVisibility = Vis(IsWidgetShown(HomeDashboardWidgets.Profit));
        LowStockCardVisibility = Vis(IsWidgetShown(HomeDashboardWidgets.LowStock));
        NotificationsCardVisibility = Vis(IsWidgetShown(HomeDashboardWidgets.Notifications));
        PartsEtaCardVisibility = Vis(IsWidgetShown(HomeDashboardWidgets.PartsEta));
    }

    private void ApplyRowSlots(IReadOnlyList<string> order, int columnsPerRow, int startRow, string[] defaults)
    {
        var slot = 0;
        foreach (var id in order)
        {
            if (!IsWidgetShown(id)) continue;
            SetWidgetSlot(id, startRow + slot / columnsPerRow, slot % columnsPerRow);
            slot++;
        }
        foreach (var id in defaults)
        {
            if (IsWidgetShown(id)) continue;
            SetWidgetSlot(id, 0, 0);
        }
    }

    private void SetWidgetSlot(string id, int row, int col)
    {
        switch (id)
        {
            case HomeDashboardWidgets.Approvals: ApprovalsCardRow = row; ApprovalsCardColumn = col; break;
            case HomeDashboardWidgets.Profit: ProfitCardRow = row; ProfitCardColumn = col; break;
            case HomeDashboardWidgets.LowStock: LowStockCardRow = row; LowStockCardColumn = col; break;
            case HomeDashboardWidgets.Notifications: NotificationsCardRow = row; NotificationsCardColumn = col; break;
            case HomeDashboardWidgets.PartsEta: PartsEtaCardRow = row; PartsEtaCardColumn = col; break;
            case HomeDashboardWidgets.Floor: FloorCardRow = row; FloorCardColumn = col; break;
            case HomeDashboardWidgets.OpenJobs: OpenJobsCardRow = row; OpenJobsCardColumn = col; break;
            case HomeDashboardWidgets.Reminders: RemindersCardRow = row; RemindersCardColumn = col; break;
        }
    }

    private void RebuildCustomizeRows()
    {
        WidgetCustomizeRows.Clear();
        foreach (var id in _layout.Row1Order.Concat(_layout.Row2Order))
        {
            if (WidgetCustomizeRows.Any(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase))) continue;
            _widgetPermitted.TryGetValue(id, out var permitted);
            WidgetCustomizeRows.Add(new HomeWidgetPrefRow
            {
                Id = id,
                Title = HomeDashboardWidgets.Titles.TryGetValue(id, out var title) ? title : id,
                Permitted = permitted,
                Hidden = WidgetHidden(id),
            });
        }
    }

    private void PersistLayout()
    {
        _settings.SaveHomeDashboardLayout(_session.User?.Id, _layout);
        ApplyWidgetLayoutAndVisibility();
        RebuildCustomizeRows();
    }

    [RelayCommand] private void OpenCustomize() { ReloadLayoutFromSettings(); RebuildCustomizeRows(); CustomizePanelVisibility = Visibility.Visible; }
    [RelayCommand] private void CloseCustomize() => CustomizePanelVisibility = Visibility.Collapsed;
    [RelayCommand]
    private void ResetDashboardLayout()
    {
        _settings.ResetHomeDashboardLayout(_session.User?.Id);
        ReloadLayoutFromSettings();
        PersistLayout();
        CustomizeHint = "Dashboard layout reset to defaults.";
    }
    [RelayCommand]
    private async Task ApplyDashboardCustomizeAsync()
    {
        PersistLayout();
        CustomizePanelVisibility = Visibility.Collapsed;
        await LoadAsync();
    }
    [RelayCommand]
    private void ToggleWidgetHidden(HomeWidgetPrefRow? row)
    {
        if (row is null || !row.Permitted) return;
        var idx = _layout.Hidden.FindIndex(h => string.Equals(h, row.Id, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) _layout.Hidden.RemoveAt(idx); else _layout.Hidden.Add(row.Id);
        PersistLayout();
        RebuildCustomizeRows();
    }
    [RelayCommand] private void MoveWidgetUp(HomeWidgetPrefRow? row) => MoveWidget(row, -1);
    [RelayCommand] private void MoveWidgetDown(HomeWidgetPrefRow? row) => MoveWidget(row, 1);
    private void MoveWidget(HomeWidgetPrefRow? row, int delta)
    {
        if (row is null) return;
        var inRow1 = _layout.Row1Order.Any(x => string.Equals(x, row.Id, StringComparison.OrdinalIgnoreCase));
        var list = inRow1 ? _layout.Row1Order : _layout.Row2Order;
        var idx = list.FindIndex(x => string.Equals(x, row.Id, StringComparison.OrdinalIgnoreCase));
        if (idx < 0) return;
        var next = idx + delta;
        if (next < 0 || next >= list.Count) return;
        list.RemoveAt(idx);
        list.Insert(next, row.Id);
        PersistLayout();
        RebuildCustomizeRows();
    }

    private static Visibility Vis(bool show) => show ? Visibility.Visible : Visibility.Collapsed;

    private string BuildGreeting()
    {
        // Prefer Brisbane wall clock; fall back to local PC time if the zone id is unavailable.
        var now = DateTimeOffset.Now;
        try
        {
            now = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, "Australia/Brisbane");
        }
        catch (TimeZoneNotFoundException)
        {
            try { now = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, "E. Australia Standard Time"); }
            catch { /* use local */ }
        }
        catch (InvalidTimeZoneException) { /* use local */ }
        var hour = now.Hour;
        var when = hour < 12 ? "Good morning" : hour < 17 ? "Good afternoon" : "Good evening";
        var name = _session.User?.Name?.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "there";
        var role = RoleAccess.Normalize(Role);
        var roleBit = string.IsNullOrEmpty(role) ? "" : $" · {char.ToUpper(role[0])}{role[1..]}";
        return $"{when}, {name}{roleBit}";
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        Error = null;
        Greeting = BuildGreeting();
        ReloadLayoutFromSettings();
        ApplyRoleChrome();
        try
        {
            var home = await _api.GetHomeAsync();
            var counts = home.Counts ?? new HomeCountsDto();
            var appointments = home.Appointments ?? new List<HomeAppointmentDto>();
            var dueJobs = home.DueJobs ?? new List<HomeJobDto>();
            var openJobs = home.OpenJobs ?? new List<HomeJobDto>();
            var reminders = home.Reminders ?? new List<HomeReminderDto>();
            Subtitle = string.IsNullOrWhiteSpace(RoleFocus)
                ? $"Brisbane · {home.Day} · {counts.Open} open · {counts.Ready} ready · {counts.Appointments} bookings"
                : $"{RoleFocus} · Brisbane · {home.Day}";
            SelectedCalendarDay = home.Day;
            AppointmentsHeader = appointments.Count == 0 ? $"No appointments · {home.Day}" : $"{appointments.Count} booking(s) · {home.Day}";
            OpenHeader = $"{counts.Open} on the floor";
            ReadyHeader = BuildReadyHeader(counts);
            Appointments.Clear();
            foreach (var row in appointments) Appointments.Add(row);
            DueJobs.Clear();
            foreach (var row in dueJobs) DueJobs.Add(row);
            try
            {
                var week = await _api.GetHomeCalendarAsync(home.Day);
                CalendarDays.Clear();
                foreach (var day in week.Days ?? Enumerable.Empty<HomeCalendarDayDto>()) CalendarDays.Add(day);
            }
            catch { /* calendar strip optional */ }
            OpenJobs.Clear();
            foreach (var row in openJobs) OpenJobs.Add(row);
            Reminders.Clear();
            foreach (var row in FilterRemindersForRole(reminders)) Reminders.Add(row);

            if (IsWidgetShown(HomeDashboardWidgets.Floor) && PromiseSectionVisibility == Visibility.Visible)
            {
                try
                {
                    var nudges = await _api.GetPromiseNudgesAsync();
                    PromiseNudges.Clear();
                    foreach (var row in nudges.Jobs ?? Enumerable.Empty<HomeJobDto>())
                    {
                        PromiseNudges.Add(new HomeJobDto
                        {
                            Id = row.Id,
                            Number = row.Number,
                            CustomerName = row.CustomerName,
                            Device = row.Device,
                            Status = row.Status,
                            PromisedOn = row.PromisedOn,
                        });
                    }
                    PromiseHeader = PromiseNudges.Count == 0
                        ? "No overdue promises"
                        : $"{PromiseNudges.Count} past promise date";
                }
                catch { PromiseHeader = ""; PromiseSectionVisibility = Visibility.Collapsed; }
            }

            if (IsWidgetShown(HomeDashboardWidgets.Floor) && DaySheetSectionVisibility == Visibility.Visible)
            {
                try
                {
                    var sheet = await _api.GetDaySheetAsync();
                    DaySheetShops.Clear();
                    foreach (var shop in sheet.Shops) DaySheetShops.Add(shop);
                    DaySheetHeader = sheet.Shops.Count <= 1
                        ? $"Day sheet · {sheet.Totals.Open} open · {sheet.Totals.Ready} ready · {sheet.Totals.Due} due"
                        : $"{sheet.Shops.Count} shops · {sheet.Totals.Open} open · {sheet.Totals.Ready} ready · {sheet.Totals.Due} due";
                }
                catch { DaySheetHeader = ""; DaySheetSectionVisibility = Visibility.Collapsed; }
            }

            if (IsWidgetShown(HomeDashboardWidgets.Reminders) && HandoffSectionVisibility == Visibility.Visible)
            {
                try
                {
                    var handoffs = await _api.GetHandoffsAsync();
                    OpenHandoffs.Clear();
                    foreach (var note in handoffs.Notes) OpenHandoffs.Add(note);
                    HandoffHeader = OpenHandoffs.Count == 0
                        ? "No open tech handoffs"
                        : $"{OpenHandoffs.Count} handoff note(s) need acknowledgement";
                }
                catch { HandoffHeader = ""; HandoffSectionVisibility = Visibility.Collapsed; }
            }

            await LoadApprovalsAsync();
            await LoadProfitAsync();
            await LoadLowStockAsync();
            await LoadNotificationsAsync();
            await LoadPartsEtaAsync();
            await LoadCounterHubAsync();

            try
            {
                if (TourSteps.Count == 0)
                {
                    var tour = await _api.GetTourAsync();
                    foreach (var step in tour.Steps) TourSteps.Add(step);
                }
            }
            catch { /* optional */ }
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private string BuildReadyHeader(HomeCountsDto counts)
    {
        var role = RoleAccess.Normalize(Role);
        var bits = new List<string>();
        if (counts.Ready > 0) bits.Add($"{counts.Ready} ready for pickup");
        if (counts.Overdue > 0) bits.Add($"{counts.Overdue} overdue");
        if (RoleAccess.Can(role, "inventory.view") && role is not "accounts" && counts.LowStock > 0)
            bits.Add($"{counts.LowStock} low stock");
        if (counts.QuotesWaiting > 0 && RoleAccess.Can(role, "quotes.edit"))
            bits.Add($"{counts.QuotesWaiting} quotes waiting");
        return bits.Count == 0 ? "Nothing urgent in the home snapshot" : string.Join(" · ", bits);
    }

    private IEnumerable<HomeReminderDto> FilterRemindersForRole(IEnumerable<HomeReminderDto> rows)
    {
        var role = RoleAccess.Normalize(Role);
        foreach (var row in rows)
        {
            var kind = (row.Kind ?? "").ToLowerInvariant();
            if (kind is "stock" && (role == "accounts" || !RoleAccess.Can(role, "inventory.view")))
                continue;
            if (kind is "quote" or "quote_expired" && !RoleAccess.Can(role, "quotes.edit"))
                continue;
            if (kind is "ready" or "overdue" && role is "accounts" or "inventory")
                continue;
            yield return row;
        }
    }

    private async Task LoadApprovalsAsync()
    {
        PendingApprovals.Clear();
        ApprovalsPermissionMessage = "";
        ApprovalsHeader = "";
        if (!IsWidgetShown(HomeDashboardWidgets.Approvals)) return;
        try
        {
            var list = await _api.GetApprovalsAsync();
            foreach (var row in list.Approvals) PendingApprovals.Add(row);
            ApprovalsHeader = PendingApprovals.Count == 0
                ? "No pending approvals"
                : $"{PendingApprovals.Count} pending approval(s)";
        }
        catch (ApiHttpException ex) when (ex.IsForbidden)
        {
            PendingApprovals.Clear();
            ApprovalsHeader = "";
            ApprovalsPermissionMessage = "You do not have permission to review approvals.";
        }
        catch
        {
            ApprovalsHeader = "Approvals unavailable.";
        }
    }

    private async Task LoadProfitAsync()
    {
        ProfitJobs.Clear();
        ProfitPermissionMessage = "";
        ProfitHeader = "";
        if (!IsWidgetShown(HomeDashboardWidgets.Profit)) return;
        try
        {
            var to = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd") + "T00:00:00.000Z";
            var from = DateTime.UtcNow.AddDays(-7).ToString("yyyy-MM-dd") + "T00:00:00.000Z";
            var report = await _api.GetProfitReportAsync(from, to);
            foreach (var row in report.Jobs.Take(8)) ProfitJobs.Add(row);
            ProfitHeader = $"Last 7 days · {report.SummaryLine}";
        }
        catch (ApiHttpException ex) when (ex.IsForbidden)
        {
            ProfitJobs.Clear();
            ProfitHeader = "";
            ProfitPermissionMessage = "You do not have permission to view profit reports.";
        }
        catch
        {
            ProfitHeader = "Profit summary unavailable.";
        }
    }

    private async Task LoadLowStockAsync()
    {
        LowStockParts.Clear();
        LowStockHeader = "";
        if (!IsWidgetShown(HomeDashboardWidgets.LowStock)) return;
        try
        {
            var browse = await _api.BrowseInventoryAsync(lowOnly: true);
            foreach (var part in browse.Parts.Where(p => p.Low).Take(12)) LowStockParts.Add(part);
            LowStockHeader = LowStockParts.Count == 0
                ? "No parts at reorder point"
                : $"{LowStockParts.Count} part(s) at or below reorder";
        }
        catch (ApiHttpException ex) when (ex.IsForbidden)
        {
            LowStockParts.Clear();
            LowStockHeader = "";
            _ = ex;
        }
        catch
        {
            LowStockHeader = "Low stock list unavailable.";
        }
    }

    private async Task LoadNotificationsAsync()
    {
        AttentionNotifications.Clear();
        NotificationsHeader = "";
        if (!IsWidgetShown(HomeDashboardWidgets.Notifications)) return;
        try
        {
            var notes = await _api.GetNotificationsAsync();
            foreach (var note in notes.Notifications
                         .Where(n => NotificationAccess.CanShowKind(Role, n.Kind) && !_settings.IsNotificationKindMuted(n.Kind))
                         .Take(10))
                AttentionNotifications.Add(note);
            NotificationsHeader = AttentionNotifications.Count == 0
                ? "No recent notifications"
                : $"{AttentionNotifications.Count} recent notification(s)";
        }
        catch
        {
            NotificationsHeader = "Notifications unavailable.";
        }
    }

    private async Task LoadPartsEtaAsync()
    {
        PartsEtaJobs.Clear();
        PartsEtaHeader = "";
        if (!IsWidgetShown(HomeDashboardWidgets.PartsEta)) return;
        try
        {
            var board = await _api.GetPartsEtaBoardAsync();
            foreach (var row in board.JobEtas.Take(10)) PartsEtaJobs.Add(row);
            PartsEtaHeader = PartsEtaJobs.Count == 0
                ? "No parts ETA jobs"
                : $"{PartsEtaJobs.Count} job(s) waiting on parts";
        }
        catch
        {
            PartsEtaHeader = "Parts ETA unavailable.";
        }
    }

    private async Task LoadCounterHubAsync()
    {
        CounterHubHeader = "";
        if (!IsWidgetShown(HomeDashboardWidgets.Notifications) || CounterHubCardVisibility != Visibility.Visible) return;
        try
        {
            var next = await _api.GetWhosNextAsync();
            var inbox = await _api.GetInboxAsync();
            var bits = new List<string>();
            if (inbox.WalkInCount > 0) bits.Add($"{inbox.WalkInCount} walk-in(s)");
            if (inbox.ReadyCount > 0) bits.Add($"{inbox.ReadyCount} ready");
            if (next.WalkIn is not null) bits.Add($"next walk-in {next.WalkIn.Name}");
            if (next.Ready is not null) bits.Add($"next pickup {next.Ready.Number}");
            CounterHubHeader = bits.Count == 0
                ? "Counter clear — no walk-ins or ready pickups"
                : string.Join(" · ", bits);
        }
        catch
        {
            CounterHubHeader = "";
        }
    }

    [RelayCommand]
    private void StartTour()
    {
        if (TourSteps.Count == 0) return;
        TourIndex = 0;
        TourTitle = TourSteps[0].Title;
        TourBody = TourSteps[0].Body;
        TourPanelVisibility = Visibility.Visible;
    }

    [RelayCommand]
    private void NextTour()
    {
        if (TourIndex + 1 >= TourSteps.Count)
        {
            TourPanelVisibility = Visibility.Collapsed;
            return;
        }
        TourIndex += 1;
        TourTitle = TourSteps[TourIndex].Title;
        TourBody = TourSteps[TourIndex].Body;
    }

    [RelayCommand]
    private void DismissTour() => TourPanelVisibility = Visibility.Collapsed;

    public async Task AckHandoffAsync(string noteId)
    {
        try
        {
            await _api.AckHandoffAsync(noteId);
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task DecideApprovalAsync(string approvalId, string decision)
    {
        try
        {
            await _api.DecideApprovalAsync(approvalId, decision);
            await LoadApprovalsAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task CheckInAppointmentAsync(string appointmentId)
    {
        try
        {
            await _api.ConvertAppointmentAsync(appointmentId);
            LastConvertedJobId = null;
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task SelectCalendarDayAsync(string day)
    {
        if (string.IsNullOrWhiteSpace(day)) return;
        SelectedCalendarDay = day;
        try
        {
            var home = await _api.GetHomeAsync(day);
            AppointmentsHeader = home.Appointments.Count == 0
                ? $"No appointments · {day}"
                : $"{home.Appointments.Count} booking(s) · {day}";
            Appointments.Clear();
            foreach (var row in home.Appointments) Appointments.Add(row);
            DueJobs.Clear();
            foreach (var row in home.DueJobs) DueJobs.Add(row);
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}

public partial class SettingsViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly IAppSettingsStore _settings;
    private readonly AuthSession _session;
    private readonly IThemeService _theme;
    private readonly IUiPreferencesService _ui;
    private readonly IKeyboardShortcutsService _shortcuts;
    private string _shopAddress = "";
    private string _shopEmail = "";
    private string _shopAbn = "";
    private List<string> _delegatablePermissions = new();

    public SettingsViewModel(ApiClient api, IAppSettingsStore settings, AuthSession session, IThemeService theme, IUiPreferencesService ui, IKeyboardShortcutsService shortcuts)
    {
        _api = api;
        _settings = settings;
        _session = session;
        _theme = theme;
        _ui = ui;
        _shortcuts = shortcuts;
        IsOwner = string.Equals(session.User?.Role, "owner", StringComparison.OrdinalIgnoreCase);
        CanManagePeople = IsOwner || string.Equals(session.User?.Role, "admin", StringComparison.OrdinalIgnoreCase);
        CanManagePricing = IsOwner || string.Equals(session.User?.Role, "admin", StringComparison.OrdinalIgnoreCase);
        CanManageSquare = IsOwner || string.Equals(session.User?.Role, "admin", StringComparison.OrdinalIgnoreCase);
        ConnectionSummary = BuildConnectionSummary(settings.LastShopName, settings.ServerUrl);
        AppVersionLabel = $"Client {ClientBrand.VersionLabel}";
        ClientUpdateHint = "Checking server for client updates…";
        ThemeIndex = ThemeService.Parse(settings.ThemeMode) switch
        {
            AppThemeMode.Light => 1,
            AppThemeMode.Dark => 2,
            _ => 0
        };
        AccentColorHex = settings.AccentColor ?? "#F08460";
        DensityIndex = UiPreferencesService.ParseDensity(settings.InterfaceDensity) == InterfaceDensity.Compact ? 1 : 0;
        PreferHighContrast = settings.PreferHighContrast;
        PreferReducedMotion = settings.PreferReducedMotion;
        AutoSubmitPinAfterSix = settings.AutoSubmitPinAfterSix;
        MutePrintNotifications = settings.IsNotificationKindMuted("print");
        MuteStockNotifications = settings.IsNotificationKindMuted("stock");
        MuteWalkInNotifications = settings.IsNotificationKindMuted("walk_in");
        MuteHealthNotifications = settings.IsNotificationKindMuted("health") || settings.IsNotificationKindMuted("money");
        UpdateReleaseNotesPath = ClientBrand.ReleaseNotesRelativePath;
        UpdateSigningNote =
            "Installed builds should come from your signed Workshop OS installer or IT channel. Authenticode / SmartScreen verification happens outside this app.";
    }

    public ObservableCollection<PersonRow> People { get; } = new();
    public ObservableCollection<PresetDto> ServicePresets { get; } = new();
    public ObservableCollection<RepairServiceDto> CatalogueServices { get; } = new();
    public ObservableCollection<PartQualityDto> CatalogueQualities { get; } = new();
    public ObservableCollection<LabourOverrideDto> CatalogueOverrides { get; } = new();
    public ObservableCollection<SquareDeviceDto> SquareDevices { get; } = new();
    public ObservableCollection<RoleInfoDto> RoleGuide { get; } = new();
    public ObservableCollection<CustomRoleDto> CustomRoles { get; } = new();
    public ObservableCollection<PermissionEditRow> PermissionEdits { get; } = new();
    public ObservableCollection<ShortcutBindingRow> ShortcutBindings { get; } = new();
    public ObservableCollection<ConsentWarningDto> ConsentWarnings { get; } = new();

    [ObservableProperty] private bool isOwner;
    [ObservableProperty] private bool canManagePeople;
    [ObservableProperty] private bool canManagePricing;
    [ObservableProperty] private bool canManageSquare;
    [ObservableProperty] private string connectionSummary = "";
    [ObservableProperty] private string appVersionLabel = "";
    [ObservableProperty] private string clientUpdateHint = "";
    [ObservableProperty] private string clientUpdateUrl = "";
    [ObservableProperty] private bool requireHandoverPhoto;
    [ObservableProperty] private bool autoFollowUpEnabled = true;
    [ObservableProperty] private string autoFollowUpDays = "2";
    [ObservableProperty] private string autoFollowUpRepeat = "3";
    [ObservableProperty] private string pairingCodeLabel = "Pairing code: …";
    [ObservableProperty] private string squareSummary = "";
    [ObservableProperty] private string shopName = "";
    [ObservableProperty] private string shopPhone = "";
    [ObservableProperty] private string termsBody = "";
    [ObservableProperty] private string termsStatus = "No published terms yet.";
    [ObservableProperty] private bool legalReviewConfirmed;
    [ObservableProperty] private string? editingWarningId;
    [ObservableProperty] private string warningTitle = "";
    [ObservableProperty] private string warningDescription = "";
    [ObservableProperty] private string warningShortDescription = "";
    [ObservableProperty] private string warningDeviceCategories = "";
    [ObservableProperty] private string warningConditionFlags = "";
    [ObservableProperty] private string warningDisplayOrder = "100";
    [ObservableProperty] private bool warningMandatory = true;
    [ObservableProperty] private bool warningRequireAck = true;
    [ObservableProperty] private string dataLossNotice = "";
    [ObservableProperty] private string refurbishedPartsNotice = "";
    [ObservableProperty] private string warrantyText = "";
    [ObservableProperty] private string aclWarrantyNote = "";
    [ObservableProperty] private string acquisitionHoldDays = "0";
    [ObservableProperty] private bool requireOwnershipEvidence = true;
    [ObservableProperty] private bool requireImeiCheck = true;
    [ObservableProperty] private bool requireAccountUnlockClear = true;
    [ObservableProperty] private bool requireWipeVerified = true;
    [ObservableProperty] private bool blockSaleUntilQcPass = true;
    [ObservableProperty] private string packagingStandard = "5.00";
    [ObservableProperty] private string packagingLarge = "9.00";
    [ObservableProperty] private string refurbOwnerSetupNotes = "OWNER SETUP REQUIRED.";
    [ObservableProperty] private int themeIndex;
    [ObservableProperty] private int densityIndex;
    [ObservableProperty] private bool preferHighContrast;
    [ObservableProperty] private bool preferReducedMotion;
    [ObservableProperty] private bool autoSubmitPinAfterSix;
    [ObservableProperty] private bool mutePrintNotifications;
    [ObservableProperty] private bool muteStockNotifications;
    [ObservableProperty] private bool muteWalkInNotifications;
    [ObservableProperty] private bool muteHealthNotifications;
    [ObservableProperty] private string accentColorHex = "#F08460";
    [ObservableProperty] private string updateServerVersion = "…";
    [ObservableProperty] private string updateReleaseNotesPath = "";
    [ObservableProperty] private string updateSigningNote = "";
    [ObservableProperty] private string updateNotes = "";
    [ObservableProperty] private int operatingModeIndex = 1;
    [ObservableProperty] private bool modMobileRepairs = true;
    [ObservableProperty] private bool modTabletRepairs = true;
    [ObservableProperty] private bool modLaptopRepairs = true;
    [ObservableProperty] private bool modDesktopRepairs = true;
    [ObservableProperty] private bool modConsoleRepairs = true;
    [ObservableProperty] private bool modRetailAccessories = true;
    [ObservableProperty] private bool modRefurbishedDevices = true;
    [ObservableProperty] private bool modBuybackTradeIns = true;
    [ObservableProperty] private bool modStaffing = true;
    [ObservableProperty] private bool modRepairBays = true;
    [ObservableProperty] private bool modComplexScheduling = true;
    [ObservableProperty] private string pinStatus = "Loading PIN status…";
    [ObservableProperty] private string pin = "";
    [ObservableProperty] private string pinConfirm = "";
    [ObservableProperty] private string newName = "";
    [ObservableProperty] private string newEmail = "";
    [ObservableProperty] private string newPassword = "";
    [ObservableProperty] private string newPin = "";
    [ObservableProperty] private int newRoleIndex;
    [ObservableProperty] private string rolesHelp =
        "Owner · full shop. Admin · people/pricing/Square. Manager · floor + reports. Counter · till. Technician · bench. Inventory · parts. Accounts · money. Trainee · restricted.";
    [ObservableProperty] private string? selectedCustomRoleId;
    [ObservableProperty] private string editCustomRoleName = "";
    [ObservableProperty] private string editCustomRoleSummary = "";
    [ObservableProperty] private int editCustomRoleBaseIndex;
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;
    [ObservableProperty] private string systemHealthSummary = "Loading system health…";
    [ObservableProperty] private string systemHealthOverall = "";
    [ObservableProperty] private string backupScheduleSummary = "";
    [ObservableProperty] private string backupUsbPath = "";
    [ObservableProperty] private string backupEveryHours = "24";
    [ObservableProperty] private bool backupScheduleEnabled = true;

    public ObservableCollection<string> BackupHistoryLines { get; } = new();

    public Visibility OwnerVisibility => IsOwner ? Visibility.Visible : Visibility.Collapsed;
    public Visibility PeopleVisibility => CanManagePeople ? Visibility.Visible : Visibility.Collapsed;
    public Visibility PricingVisibility => CanManagePricing ? Visibility.Visible : Visibility.Collapsed;
    public Visibility SquareVisibility => CanManageSquare ? Visibility.Visible : Visibility.Collapsed;

    partial void OnIsOwnerChanged(bool value) => OnPropertyChanged(nameof(OwnerVisibility));
    partial void OnCanManagePeopleChanged(bool value) => OnPropertyChanged(nameof(PeopleVisibility));
    partial void OnCanManagePricingChanged(bool value) => OnPropertyChanged(nameof(PricingVisibility));
    partial void OnCanManageSquareChanged(bool value) => OnPropertyChanged(nameof(SquareVisibility));

    partial void OnThemeIndexChanged(int value)
    {
        var mode = value switch
        {
            1 => AppThemeMode.Light,
            2 => AppThemeMode.Dark,
            _ => AppThemeMode.System
        };
        _theme.Apply(mode);
        if (PreferHighContrast)
            _ui.ApplyHighContrast(true);
        Info = mode switch
        {
            AppThemeMode.Light => "Light mode on.",
            AppThemeMode.Dark => "Dark mode on.",
            _ => "Matching Windows theme."
        };
    }

    partial void OnDensityIndexChanged(int value)
    {
        _ui.ApplyDensity(value == 1 ? InterfaceDensity.Compact : InterfaceDensity.Comfortable);
        Info = value == 1 ? "Compact density on this PC." : "Comfortable density on this PC.";
    }

    partial void OnPreferHighContrastChanged(bool value)
    {
        _ui.ApplyHighContrast(value);
        if (!value)
            _theme.ApplyAccent(_settings.AccentColor);
        Info = value ? "High contrast text and borders on." : "High contrast off.";
    }

    partial void OnPreferReducedMotionChanged(bool value)
    {
        _ui.ApplyReducedMotion(value);
        Info = value ? "Reduced motion on — shell animations are shortened." : "Animations restored.";
    }

    partial void OnAutoSubmitPinAfterSixChanged(bool value)
    {
        _settings.AutoSubmitPinAfterSix = value;
        Info = value
            ? "PIN login will submit automatically after six digits."
            : "PIN login waits for Enter or Sign in (recommended).";
    }

    partial void OnMutePrintNotificationsChanged(bool value)
    {
        _settings.SetNotificationKindMuted("print", value);
        Info = value ? "Print notifications muted on this PC." : "Print notifications enabled.";
    }

    partial void OnMuteStockNotificationsChanged(bool value)
    {
        _settings.SetNotificationKindMuted("stock", value);
        Info = value ? "Stock notifications muted on this PC." : "Stock notifications enabled.";
    }

    partial void OnMuteWalkInNotificationsChanged(bool value)
    {
        _settings.SetNotificationKindMuted("walk_in", value);
        Info = value ? "Walk-in notifications muted on this PC." : "Walk-in notifications enabled.";
    }

    partial void OnMuteHealthNotificationsChanged(bool value)
    {
        _settings.SetNotificationKindMuted("health", value);
        _settings.SetNotificationKindMuted("money", value);
        Info = value ? "Health and cash drift alerts muted on this PC." : "Owner health alerts enabled.";
    }

    [RelayCommand]
    private void ApplyAccent()
    {
        try
        {
            _theme.ApplyAccent(AccentColorHex);
            Info = $"Accent set to {AccentColorHex}.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        Error = null;
        try
        {
            IsOwner = string.Equals(_session.User?.Role, "owner", StringComparison.OrdinalIgnoreCase);
            CanManagePeople = IsOwner || string.Equals(_session.User?.Role, "admin", StringComparison.OrdinalIgnoreCase);
            CanManagePricing = IsOwner || string.Equals(_session.User?.Role, "admin", StringComparison.OrdinalIgnoreCase);
            CanManageSquare = IsOwner || string.Equals(_session.User?.Role, "admin", StringComparison.OrdinalIgnoreCase);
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
            if (settings.Pricing is not null)
            {
                var markupBps = settings.Pricing.DefaultMarkupBps ?? settings.Pricing.ShopMarkupBps;
                MarkupPercent = (markupBps / 100m).ToString("0.##");
                DefaultLabour = (settings.Pricing.DefaultLabourCents / 100m).ToString("0.00");
                GstRegistered = settings.Pricing.GstRegistered;
            }
            if (settings.Diagnostic is not null)
            {
                DiagnosticFee = (settings.Diagnostic.FeeCents / 100m).ToString("0.00");
                DiagnosticPolicyIndex = settings.Diagnostic.Policy == "keep_separate" ? 1 : 0;
            }
            ApplyIntegrations(settings.Integrations);
            ServicePresets.Clear();
            foreach (var preset in settings.Presets) ServicePresets.Add(preset);
            try
            {
                var discovery = await _api.GetDiscoveryAsync();
                PairingCodeLabel = string.IsNullOrWhiteSpace(discovery.PairingCode)
                    ? "Pairing code unavailable"
                    : $"Pairing code: {discovery.PairingCode}  (other PCs enter this on connect)";
            }
            catch
            {
                PairingCodeLabel = "Pairing code unavailable";
            }
            await LoadSmsTemplatesAsync();
            await LoadPinStatusAsync();
            await LoadNoticeTemplatesAsync();
            await CheckClientUpdateAsync();
            await LoadShopFloorAsync();
            if (CanManagePeople)
            {
                await LoadBusinessModeAsync();
                await LoadPeopleAsync();
                await LoadRolesCatalogueAsync();
            }
            LoadShortcutBindings();
            if (CanManagePricing)
            {
                await LoadFaultChipsAsync();
                await LoadCatalogueAsync();
                await LoadRefurbRulesAsync();
            }
            if (CanManageSquare) await LoadSquareAsync();
            await LoadCashRegisterAsync();
            if (IsOwner)
            {
                await LoadConsentWarningsAsync();
                await LoadTrainingModeAsync();
                await LoadBreakEvenAsync();
                await LoadRetentionPolicyAsync();
                await LoadWebsiteIntegrationAsync();
                await LoadBackupRecoveryAsync();
            }
            await RefreshSystemHealthAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private async Task LoadBackupRecoveryAsync()
    {
        try
        {
            var schedule = await _api.GetBackupScheduleAsync();
            BackupUsbPath = schedule.CopyToPath ?? "";
            BackupEveryHours = schedule.EveryHours.ToString();
            BackupScheduleEnabled = schedule.Enabled;
            BackupScheduleSummary = schedule.Enabled
                ? $"Automatic backup every {schedule.EveryHours}h · last run {schedule.LastRunAt ?? "never"}"
                : "Scheduled backup is off";
            var backups = await _api.GetBackupsAsync();
            BackupHistoryLines.Clear();
            foreach (var b in backups.Backups.Take(20)) BackupHistoryLines.Add(b.DisplayLine);
        }
        catch
        {
            BackupScheduleSummary = "Could not load backup status.";
            BackupHistoryLines.Clear();
        }
    }

    [RelayCommand]
    private async Task SaveBackupScheduleAsync()
    {
        Error = null;
        try
        {
            if (!int.TryParse(BackupEveryHours, out var hours) || hours < 1) hours = 24;
            await _api.SaveBackupScheduleAsync(BackupScheduleEnabled, hours, BackupUsbPath.Trim());
            Info = "Backup schedule saved.";
            await LoadBackupRecoveryAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task RunBackupNowAsync()
    {
        Error = null;
        try
        {
            await _api.CreateBackupNowAsync();
            await _api.RunBackupAsync();
            Info = "Backup written. If a USB/folder copy path is set, a copy was attempted there.";
            await LoadBackupRecoveryAsync();
            await RefreshSystemHealthAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task RestoreTestLatestBackupAsync()
    {
        Error = null;
        try
        {
            var backups = await _api.GetBackupsAsync();
            var latest = backups.Backups.FirstOrDefault();
            if (latest is null || string.IsNullOrWhiteSpace(latest.Id))
                throw new InvalidOperationException("No backups yet — run Backup now first.");
            await _api.RestoreTestAsync(latest.Id);
            Info = $"Restore test OK for {latest.DisplayLine}. This did not change production data.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task OpenBackupRecoveryDocAsync()
    {
        Error = null;
        var relative = "docs/BACKUP_RECOVERY.md";
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, relative),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", relative)),
        };
        foreach (var path in candidates)
        {
            if (!File.Exists(path)) continue;
            try
            {
                await Windows.System.Launcher.LaunchUriAsync(new Uri(path));
                Info = "Opened backup & recovery guide.";
                return;
            }
            catch { /* try next */ }
        }

        var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText(relative);
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
        Info = "Guide path copied (docs/BACKUP_RECOVERY.md).";
    }

    [RelayCommand]
    private async Task RefreshSystemHealthAsync()
    {
        try
        {
            var online = _api.IsOnline ? "online" : "offline";
            var health = await _api.GetHealthDetailAsync();
            SystemHealthOverall = health.OverallStatus switch
            {
                "healthy" => "Healthy",
                "attention" => "Needs attention",
                _ => "Critical",
            };
            var backup = health.BackupStale ? "backup overdue" : $"backup {health.LastBackupAgeHours ?? 0}h";
            SystemHealthSummary =
                $"Server {online} · DB {(health.Database.Ok ? "ok" : "down")} · v{health.Version.Version} · {backup} · " +
                $"Square {health.Integrations.Square.Status} · SMS {health.Integrations.Sms.Status} · " +
                $"Email {health.Integrations.Email.Status} · Web {health.Integrations.Website.Status}" +
                (_api.PendingOffline > 0 ? $" · {_api.PendingOffline} queued on this PC" : "");
        }
        catch (Exception ex)
        {
            SystemHealthSummary = ex.Message;
            SystemHealthOverall = "Unknown";
        }
    }

    private static int IndexFromOperatingMode(string? mode) => mode switch
    {
        "home_workshop" => 0,
        "retail" => 2,
        "multi_location" => 3,
        _ => 1,
    };

    private static string OperatingModeFromIndex(int index) => index switch
    {
        0 => "home_workshop",
        2 => "retail",
        3 => "multi_location",
        _ => "small_shop",
    };

    private async Task LoadBusinessModeAsync()
    {
        try
        {
            var mode = await _api.GetBusinessModeAsync();
            OperatingModeIndex = IndexFromOperatingMode(mode.OperatingMode);
            ApplyModulesToUi(mode.Modules);
        }
        catch { /* optional */ }
    }

    private void ApplyModulesToUi(BusinessModulesDto? modules)
    {
        var m = modules ?? new BusinessModulesDto();
        ModMobileRepairs = m.MobileRepairs;
        ModTabletRepairs = m.TabletRepairs;
        ModLaptopRepairs = m.LaptopRepairs;
        ModDesktopRepairs = m.DesktopRepairs;
        ModConsoleRepairs = m.ConsoleRepairs;
        ModRetailAccessories = m.RetailAccessories;
        ModRefurbishedDevices = m.RefurbishedDevices;
        ModBuybackTradeIns = m.BuybackTradeIns;
        ModStaffing = m.Staffing;
        ModRepairBays = m.RepairBays;
        ModComplexScheduling = m.ComplexScheduling;
    }

    private object ModulesPayloadFromUi() => new
    {
        mobileRepairs = ModMobileRepairs,
        tabletRepairs = ModTabletRepairs,
        laptopRepairs = ModLaptopRepairs,
        desktopRepairs = ModDesktopRepairs,
        consoleRepairs = ModConsoleRepairs,
        retailAccessories = ModRetailAccessories,
        refurbishedDevices = ModRefurbishedDevices,
        buybackTradeIns = ModBuybackTradeIns,
        staffing = ModStaffing,
        repairBays = ModRepairBays,
        complexScheduling = ModComplexScheduling,
    };

    [RelayCommand]
    private async Task SaveBusinessModeAsync()
    {
        try
        {
            var mode = await _api.SaveBusinessModeAsync(OperatingModeFromIndex(OperatingModeIndex));
            OperatingModeIndex = IndexFromOperatingMode(mode.OperatingMode);
            ApplyModulesToUi(mode.Modules);
            Info = $"Operating mode set to {mode.OperatingMode.Replace('_', ' ')}.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveBusinessModulesAsync()
    {
        try
        {
            var mode = await _api.SaveBusinessModeWithModulesAsync(
                OperatingModeFromIndex(OperatingModeIndex),
                ModulesPayloadFromUi());
            OperatingModeIndex = IndexFromOperatingMode(mode.OperatingMode);
            ApplyModulesToUi(mode.Modules);
            Info = "Module toggles saved. Navigation updates after the next shell refresh.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private async Task CheckClientUpdateAsync()
    {
        try
        {
            var update = await _api.GetClientUpdateAsync(ClientBrand.Version);
            ClientUpdateUrl = update.DownloadUrl;
            UpdateServerVersion = update.ServerVersion;
            UpdateNotes = string.IsNullOrWhiteSpace(update.Notes) ? "No extra release notes from server." : update.Notes;
            if (update.Required)
                ClientUpdateHint = $"Client update required · server {update.ServerLabel}. Download: {update.DownloadUrl}";
            else if (update.UpdateAvailable)
                ClientUpdateHint = $"Update available · server {update.ServerLabel}. {update.Notes}";
            else
                ClientUpdateHint = $"Client matches server ({update.ServerLabel}).";
            AppVersionLabel = $"Client {ClientBrand.VersionLabel} · Server {update.ServerVersion}";
            OnPropertyChanged(nameof(UpdateDownloadVisibility));
        }
        catch
        {
            ClientUpdateHint = "Could not check client updates (older server?).";
            try
            {
                var health = await _api.GetHealthDetailAsync();
                UpdateServerVersion = health.Version.Version;
                AppVersionLabel = $"Client {ClientBrand.VersionLabel} · Server {health.Version.Version}";
            }
            catch
            {
                UpdateServerVersion = "Unavailable";
            }
        }
    }

    public Visibility UpdateDownloadVisibility =>
        string.IsNullOrWhiteSpace(ClientUpdateUrl) ? Visibility.Collapsed : Visibility.Visible;

    partial void OnClientUpdateUrlChanged(string value) => OnPropertyChanged(nameof(UpdateDownloadVisibility));

    [RelayCommand]
    private async Task RefreshUpdatesAsync() => await CheckClientUpdateAsync();

    [RelayCommand]
    private async Task OpenUpdateDownloadAsync()
    {
        if (string.IsNullOrWhiteSpace(ClientUpdateUrl)) return;
        try
        {
            await Windows.System.Launcher.LaunchUriAsync(new Uri(ClientUpdateUrl));
            Info = "Opening update download…";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task OpenReleaseNotesAsync()
    {
        Error = null;
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, ClientBrand.ReleaseNotesRelativePath),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ClientBrand.ReleaseNotesRelativePath)),
        };
        foreach (var path in candidates)
        {
            if (!File.Exists(path)) continue;
            try
            {
                await Windows.System.Launcher.LaunchUriAsync(new Uri(path));
                Info = "Opened release notes.";
                return;
            }
            catch { /* try next */ }
        }

        var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText(ClientBrand.ReleaseNotesRelativePath);
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
        Info = $"Release notes path copied ({ClientBrand.ReleaseNotesRelativePath}).";
    }

    private async Task LoadShopFloorAsync()
    {
        try
        {
            var floor = await _api.GetShopFloorSettingsAsync();
            RequireHandoverPhoto = floor.RequireHandoverPhotoBeforeReady;
            AutoFollowUpEnabled = floor.AutoFollowUpEnabled;
            AutoFollowUpDays = floor.AutoFollowUpAfterDays.ToString();
            AutoFollowUpRepeat = floor.AutoFollowUpRepeatDays.ToString();
        }
        catch { /* optional */ }
    }

    [RelayCommand]
    private async Task SaveShopFloorAsync()
    {
        try
        {
            if (!int.TryParse(AutoFollowUpDays, out var days)) days = 2;
            if (!int.TryParse(AutoFollowUpRepeat, out var repeat)) repeat = 3;
            await _api.SaveShopFloorSettingsAsync(new
            {
                requireHandoverPhotoBeforeReady = RequireHandoverPhoto,
                autoFollowUpEnabled = AutoFollowUpEnabled,
                autoFollowUpAfterDays = days,
                autoFollowUpRepeatDays = repeat,
                clientMinVersion = ClientBrand.Version,
            });
            Info = "Shop-floor rules saved.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [ObservableProperty] private string squareTokenHint = "";
    [ObservableProperty] private string squareAccessToken = "";
    [ObservableProperty] private string squareLocationId = "";
    [ObservableProperty] private int squareEnvironmentIndex;
    [ObservableProperty] private string squareDeviceName = "Front counter";
    [ObservableProperty] private string squarePairMessage = "";

    [ObservableProperty] private bool cashRegisterRequired;
    [ObservableProperty] private string cashSessionStatus = "Loading till…";
    [ObservableProperty] private string cashOpeningFloat = "100.00";
    [ObservableProperty] private string cashOpenNotes = "";
    [ObservableProperty] private string cashMoveAmount = "";
    [ObservableProperty] private string cashMoveReason = "";
    [ObservableProperty] private string cashCounted = "";
    [ObservableProperty] private string cashCloseNotes = "";
    [ObservableProperty] private string cashVarianceResult = "";
    [ObservableProperty] private bool cashSessionOpen;
    public Visibility CashOpenVisibility => CashSessionOpen ? Visibility.Collapsed : Visibility.Visible;
    public Visibility CashSessionActionsVisibility => CashSessionOpen ? Visibility.Visible : Visibility.Collapsed;
    partial void OnCashSessionOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(CashOpenVisibility));
        OnPropertyChanged(nameof(CashSessionActionsVisibility));
    }

    private async Task LoadCashRegisterAsync()
    {
        try
        {
            var settings = await _api.GetCashRegisterSettingsAsync();
            CashRegisterRequired = settings.Required;
            var response = await _api.GetCashRegisterSessionAsync();
            ApplyCashSession(response.Session);
        }
        catch (Exception ex)
        {
            CashSessionStatus = "Cash register unavailable on this server.";
            CashSessionOpen = false;
            CashVarianceResult = "";
            Error ??= ex.Message;
        }
    }

    private void ApplyCashSession(CashSessionDto? session)
    {
        CashSessionOpen = session?.IsOpen == true;
        if (session?.IsOpen == true)
        {
            CashSessionStatus = session.StatusLine;
            CashOpeningFloat = (session.OpeningFloatCents / 100m).ToString("0.00");
            CashVarianceResult = "";
        }
        else if (session is not null && !string.IsNullOrWhiteSpace(session.VarianceLine))
        {
            CashSessionStatus = "Till closed.";
            CashVarianceResult = session.VarianceLine;
        }
        else
        {
            CashSessionStatus = CashRegisterRequired
                ? "No open till — open before taking cash (required in shop settings)."
                : "No open till.";
            CashVarianceResult = "";
        }
    }

    [RelayCommand]
    private async Task SaveCashRegisterSettingsAsync()
    {
        Info = null; Error = null;
        try
        {
            var saved = await _api.SaveCashRegisterSettingsAsync(CashRegisterRequired);
            CashRegisterRequired = saved.Required;
            Info = saved.Required
                ? "Cash register required before cash sales."
                : "Cash register optional.";
            await LoadCashRegisterAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task OpenCashRegisterAsync()
    {
        Info = null; Error = null;
        try
        {
            var cents = ParseDollarsToCents(CashOpeningFloat);
            if (cents < 0) throw new InvalidOperationException("Enter opening float in dollars (e.g. 100.00).");
            var session = await _api.OpenCashRegisterAsync(cents, string.IsNullOrWhiteSpace(CashOpenNotes) ? null : CashOpenNotes.Trim());
            ApplyCashSession(session);
            CashOpenNotes = "";
            Info = $"Till opened with float {Money.Aud(session.OpeningFloatCents)}.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task AddCashAsync() => await MoveCashAsync("add");

    [RelayCommand]
    private async Task RemoveCashAsync() => await MoveCashAsync("remove");

    private async Task MoveCashAsync(string kind)
    {
        Info = null; Error = null;
        try
        {
            var cents = ParseDollarsToCents(CashMoveAmount);
            if (cents <= 0) throw new InvalidOperationException("Enter an amount greater than zero.");
            var reason = CashMoveReason.Trim();
            if (string.IsNullOrWhiteSpace(reason))
                throw new InvalidOperationException("Enter a reason for the cash movement.");
            await _api.MoveCashRegisterAsync(kind, cents, reason);
            CashMoveAmount = "";
            CashMoveReason = "";
            Info = kind == "add" ? $"Added {Money.Aud(cents)} to the till." : $"Removed {Money.Aud(cents)} from the till.";
            await LoadCashRegisterAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task CloseCashRegisterAsync()
    {
        Info = null; Error = null;
        try
        {
            var cents = ParseDollarsToCents(CashCounted);
            if (cents < 0) throw new InvalidOperationException("Enter counted cash in dollars.");
            var session = await _api.CloseCashRegisterAsync(cents, string.IsNullOrWhiteSpace(CashCloseNotes) ? null : CashCloseNotes.Trim());
            ApplyCashSession(session);
            CashCounted = "";
            CashCloseNotes = "";
            CashVarianceResult = session.VarianceLine;
            Info = string.IsNullOrWhiteSpace(session.VarianceLine)
                ? "Till closed."
                : $"Till closed · {session.VarianceLine}";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private async Task LoadSquareAsync()
    {
        try
        {
            var status = await _api.GetSquareStatusAsync();
            ApplySquareStatus(status);
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private void ApplySquareStatus(SquareDto status)
    {
        SquareSummary = status.LiveTerminalEnabled
            ? "Square: live Terminal is on."
            : $"Square: {status.Mode}.";
        SquareTokenHint = status.Configured
            ? $"Access token saved ({status.Hint}). Leave blank to keep it."
            : "No Square access token yet — sandbox practice still works.";
        SquareLocationId = status.LocationId ?? "";
        SquareEnvironmentIndex = status.Environment == "production" ? 1 : 0;
        SquareAccessToken = "";
        SquareDevices.Clear();
        foreach (var device in status.Devices) SquareDevices.Add(device);
    }

    private void ApplyIntegrations(IntegrationsDto? integrations)
    {
        if (integrations is null) return;
        SmsProviderIndex = integrations.Sms.Provider == "twilio" ? 1 : 0;
        SmsApiUrl = integrations.Sms.ApiUrl;
        SmsFrom = integrations.Sms.From;
        SmsAccountSid = integrations.Sms.AccountSid;
        SmsKeyHint = integrations.Sms.Configured
            ? $"SMS key saved ({integrations.Sms.Hint}). Leave blank to keep it."
            : "No SMS API key yet — messages stay simulated.";
        SmsApiKey = "";
        ImeiApiUrl = integrations.Imei.ApiUrl;
        ImeiKeyHint = integrations.Imei.Configured
            ? $"IMEI key saved ({integrations.Imei.Hint}). Leave blank to keep it."
            : "No IMEI lookup key yet.";
        ImeiApiKey = "";
    }

    private async Task LoadPinStatusAsync()
    {
        try
        {
            var status = await _api.GetMyPinAsync();
            PinStatus = status.HasPin
                ? "You have a PIN. Use it on the sign-in screen, or replace it below."
                : "No PIN yet. Set one so you can unlock with digits at the counter.";
        }
        catch (Exception ex) { PinStatus = ex.Message; }
    }

    private async Task LoadPeopleAsync()
    {
        try
        {
            try
            {
                await LoadRolesCatalogueAsync();
            }
            catch { /* role guide is optional */ }

            var list = await _api.GetUsersAsync();
            People.Clear();
            foreach (var user in list.Users)
            {
                var active = user.Active is null or 1;
                People.Add(new PersonRow
                {
                    Id = user.Id,
                    Name = user.Name,
                    Email = user.Email,
                    Role = user.Role,
                    RoleIndex = PersonRow.IndexForRole(user.Role),
                    PinLabel = user.HasPin ? "PIN on" : "no PIN",
                    IsActive = active,
                });
            }
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SetPersonRoleAsync(PersonRow? person)
    {
        if (person is null || person.IsOwnerRole) return;
        Info = null; Error = null;
        try
        {
            var role = PersonRow.RoleForIndex(person.RoleIndex);
            await _api.SetUserRoleAsync(person.Id, role);
            Info = $"{person.Name} is now {role}.";
            await LoadPeopleAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task DeactivatePersonAsync(PersonRow? person)
    {
        if (person is null || person.IsOwnerRole) return;
        Info = null; Error = null;
        try
        {
            await _api.DeactivateUserAsync(person.Id);
            Info = $"{person.Name} deactivated.";
            await LoadPeopleAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ActivatePersonAsync(PersonRow? person)
    {
        if (person is null || person.IsOwnerRole) return;
        Info = null; Error = null;
        try
        {
            await _api.ActivateUserAsync(person.Id);
            Info = $"{person.Name} activated.";
            await LoadPeopleAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SavePinAsync()
    {
        Info = null; Error = null;
        try
        {
            var digits = new string(Pin.Where(char.IsDigit).ToArray());
            if (digits.Length is < 4 or > 6) throw new InvalidOperationException("PIN must be 4–6 digits.");
            if (Pin != PinConfirm) throw new InvalidOperationException("PINs do not match.");
            await _api.SetMyPinAsync(digits);
            Info = "PIN saved. You can use it on the sign-in screen.";
            await LoadPinStatusAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ClearPinAsync()
    {
        Info = null; Error = null;
        try
        {
            await _api.SetMyPinAsync(null);
            Info = "PIN removed. Use email and password to sign in.";
            await LoadPinStatusAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task AddPersonAsync()
    {
        Info = null; Error = null;
        try
        {
            var role = PersonRow.RoleForIndex(NewRoleIndex);
            var pin = string.IsNullOrWhiteSpace(NewPin) ? null : new string(NewPin.Where(char.IsDigit).ToArray());
            await _api.CreateUserAsync(NewName.Trim(), NewEmail.Trim(), NewPassword, role, pin);
            NewName = "";
            NewEmail = "";
            NewPassword = "";
            NewPin = "";
            Info = "Person added. They can sign in now.";
            await LoadPeopleAsync();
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
    private async Task RegeneratePairingCodeAsync()
    {
        Info = null; Error = null;
        try
        {
            var discovery = await _api.RegeneratePairingCodeAsync();
            PairingCodeLabel = $"Pairing code: {discovery.PairingCode}  (other PCs enter this on connect)";
            Info = "New pairing code ready.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task EraseServerAccountsAsync()
    {
        Info = null; Error = null;
        try
        {
            try
            {
                await _api.ResetLocalSetupAsync();
            }
            catch (Exception apiEx) when (LocalServerWipe.IsLocalUrl(_settings.ServerUrl))
            {
                var (wiped, detail) = LocalServerWipe.TryWipePglite();
                if (!wiped) throw new InvalidOperationException(detail, apiEx);
                _settings.ClearTokens();
                _settings.LastShopName = null;
                Info = detail;
                if (App.MainWindowInstance is MainWindow w0)
                    w0.AppRootFrame.Navigate(typeof(ServerConnectPage));
                return;
            }

            _settings.ClearTokens();
            _settings.LastShopName = null;
            Info = "Server accounts erased. Create the owner again.";
            if (App.MainWindowInstance is MainWindow w)
                w.AppRootFrame.Navigate(typeof(SetupPage));
        }
        catch (Exception ex) { Error = ex.Message; }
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

    private async Task LoadConsentWarningsAsync()
    {
        try
        {
            var list = await _api.GetConsentWarningsAsync(includeInactive: true);
            ConsentWarnings.Clear();
            foreach (var warning in list.Warnings) ConsentWarnings.Add(warning);
        }
        catch
        {
            ConsentWarnings.Clear();
        }
    }

    public void EditConsentWarning(ConsentWarningDto warning)
    {
        EditingWarningId = warning.Id;
        WarningTitle = warning.Title;
        WarningDescription = warning.Description;
        WarningShortDescription = warning.ShortDescription;
        WarningDeviceCategories = string.Join(", ", warning.DeviceCategories);
        WarningConditionFlags = string.Join(", ", warning.ConditionFlags);
        WarningDisplayOrder = warning.DisplayOrder.ToString();
        WarningMandatory = warning.Mandatory;
        WarningRequireAck = warning.RequireAck;
        Info = $"Editing warning · {warning.Title}";
    }

    [RelayCommand]
    private void ClearConsentWarningEditor()
    {
        EditingWarningId = null;
        WarningTitle = WarningDescription = WarningShortDescription = "";
        WarningDeviceCategories = WarningConditionFlags = "";
        WarningDisplayOrder = "100";
        WarningMandatory = true;
        WarningRequireAck = true;
        Info = null;
    }

    [RelayCommand]
    private async Task SaveConsentWarningAsync()
    {
        Info = null; Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(WarningTitle))
                throw new InvalidOperationException("Enter a warning title.");
            if (string.IsNullOrWhiteSpace(WarningDescription))
                throw new InvalidOperationException("Enter the customer-facing warning description.");
            if (!int.TryParse(WarningDisplayOrder.Trim(), out var order) || order < 0)
                throw new InvalidOperationException("Display order must be 0 or a positive whole number.");
            static string[] SplitCsv(string raw) =>
                raw.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var body = new
            {
                title = WarningTitle.Trim(),
                description = WarningDescription.Trim(),
                shortDescription = string.IsNullOrWhiteSpace(WarningShortDescription)
                    ? WarningTitle.Trim()
                    : WarningShortDescription.Trim(),
                deviceCategories = SplitCsv(WarningDeviceCategories),
                conditionFlags = SplitCsv(WarningConditionFlags),
                mandatory = WarningMandatory,
                requireAck = WarningRequireAck,
                displayOrder = order,
                active = true,
            };
            if (string.IsNullOrWhiteSpace(EditingWarningId))
                await _api.SaveConsentWarningAsync(body);
            else
                await _api.UpdateConsentWarningAsync(EditingWarningId, body);
            Info = string.IsNullOrWhiteSpace(EditingWarningId) ? "Warning created." : "Warning updated.";
            ClearConsentWarningEditor();
            await LoadConsentWarningsAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task DeactivateConsentWarningAsync(ConsentWarningDto? warning)
    {
        if (warning is null) return;
        Info = null; Error = null;
        try
        {
            await _api.DeactivateConsentWarningAsync(warning.Id);
            if (EditingWarningId == warning.Id) ClearConsentWarningEditor();
            Info = $"Deactivated · {warning.Title}";
            await LoadConsentWarningsAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private async Task LoadNoticeTemplatesAsync()
    {
        try
        {
            var raw = await _api.GetNoticeTemplatesAsync();
            var json = System.Text.Json.JsonSerializer.Serialize(raw);
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("dataLossNotice", out var d)) DataLossNotice = d.GetString() ?? "";
            if (root.TryGetProperty("refurbishedPartsNotice", out var r)) RefurbishedPartsNotice = r.GetString() ?? "";
            if (root.TryGetProperty("warrantyText", out var w)) WarrantyText = w.GetString() ?? "";
            if (root.TryGetProperty("aclWarrantyNote", out var a)) AclWarrantyNote = a.GetString() ?? "";
        }
        catch { /* optional on older servers */ }
    }

    private async Task LoadRefurbRulesAsync()
    {
        try
        {
            var raw = await _api.GetRefurbRulesAsync();
            var json = System.Text.Json.JsonSerializer.Serialize(raw);
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("acquisitionHoldDays", out var h)) AcquisitionHoldDays = h.GetInt32().ToString();
            if (root.TryGetProperty("requireOwnershipEvidence", out var o)) RequireOwnershipEvidence = o.GetBoolean();
            if (root.TryGetProperty("requireImeiCheck", out var i)) RequireImeiCheck = i.GetBoolean();
            if (root.TryGetProperty("requireAccountUnlockClear", out var u)) RequireAccountUnlockClear = u.GetBoolean();
            if (root.TryGetProperty("requireWipeVerified", out var v)) RequireWipeVerified = v.GetBoolean();
            if (root.TryGetProperty("blockSaleUntilQcPass", out var b)) BlockSaleUntilQcPass = b.GetBoolean();
            if (root.TryGetProperty("packagingStandardCents", out var ps)) PackagingStandard = (ps.GetInt64() / 100.0).ToString("0.00");
            if (root.TryGetProperty("packagingLargeCents", out var pl)) PackagingLarge = (pl.GetInt64() / 100.0).ToString("0.00");
            if (root.TryGetProperty("ownerSetupNotes", out var n)) RefurbOwnerSetupNotes = n.GetString() ?? "";
        }
        catch { /* optional */ }
    }

    [RelayCommand]
    private async Task SaveNoticeTemplatesAsync()
    {
        Info = null; Error = null;
        try
        {
            await _api.SaveNoticeTemplatesAsync(new
            {
                dataLossNotice = DataLossNotice,
                refurbishedPartsNotice = RefurbishedPartsNotice,
                warrantyText = WarrantyText,
                aclWarrantyNote = AclWarrantyNote,
            });
            Info = "Notice templates saved.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveRefurbRulesAsync()
    {
        Info = null; Error = null;
        try
        {
            if (!int.TryParse(AcquisitionHoldDays.Trim(), out var days) || days < 0)
                throw new InvalidOperationException("Enter acquisition hold days as 0 or a positive whole number.");
            if (!decimal.TryParse(PackagingStandard, out var std) || !decimal.TryParse(PackagingLarge, out var large))
                throw new InvalidOperationException("Enter packaging costs in dollars.");
            await _api.SaveRefurbRulesAsync(new
            {
                acquisitionHoldDays = days,
                requireOwnershipEvidence = RequireOwnershipEvidence,
                requireImeiCheck = RequireImeiCheck,
                requireAccountUnlockClear = RequireAccountUnlockClear,
                requireWipeVerified = RequireWipeVerified,
                blockSaleUntilQcPass = BlockSaleUntilQcPass,
                packagingStandardCents = (long)Math.Round(std * 100m),
                packagingLargeCents = (long)Math.Round(large * 100m),
            });
            Info = "Refurb rules saved.";
            await LoadRefurbRulesAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [ObservableProperty] private string smsQuote = "";
    [ObservableProperty] private string smsParts = "";
    [ObservableProperty] private string smsReady = "";
    [ObservableProperty] private string smsEta = "";
    [ObservableProperty] private string markupPercent = "10";
    [ObservableProperty] private string defaultLabour = "50.00";
    [ObservableProperty] private bool gstRegistered = true;
    [ObservableProperty] private string diagnosticFee = "30.00";
    [ObservableProperty] private int diagnosticPolicyIndex;
    [ObservableProperty] private int smsProviderIndex;
    [ObservableProperty] private string smsApiUrl = "";
    [ObservableProperty] private string smsApiKey = "";
    [ObservableProperty] private string smsFrom = "";
    [ObservableProperty] private string smsAccountSid = "";
    [ObservableProperty] private string smsKeyHint = "";
    [ObservableProperty] private string imeiApiUrl = "";
    [ObservableProperty] private string imeiApiKey = "";
    [ObservableProperty] private string imeiKeyHint = "";
    [ObservableProperty] private string serviceDeviceModel = "";
    [ObservableProperty] private string serviceRepairType = "";
    [ObservableProperty] private string servicePartGrade = "";
    [ObservableProperty] private string serviceLabour = "";
    [ObservableProperty] private string serviceMinutes = "45";
    [ObservableProperty] private string? editingServiceId;
    [ObservableProperty] private int catalogueTabIndex;
    [ObservableProperty] private string quoteValidityDays = "14";
    [ObservableProperty] private string quoteFooterText = "";
    [ObservableProperty] private string catalogueServiceName = "";
    [ObservableProperty] private string catalogueServiceLabour = "80.00";
    [ObservableProperty] private string catalogueServiceMinutes = "60";
    [ObservableProperty] private string? editingCatalogueServiceId;
    [ObservableProperty] private string qualityName = "";
    [ObservableProperty] private string qualityCode = "";
    [ObservableProperty] private string qualityDescription = "";
    [ObservableProperty] private string overrideBrand = "Apple";
    [ObservableProperty] private string overrideModel = "";
    [ObservableProperty] private string overrideLabour = "80.00";
    [ObservableProperty] private RepairServiceDto? overrideService;

    public Visibility CatalogueRepairVisibility => CatalogueTabIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility CatalogueQualityVisibility => CatalogueTabIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility CatalogueOverrideVisibility => CatalogueTabIndex == 2 ? Visibility.Visible : Visibility.Collapsed;

    partial void OnCatalogueTabIndexChanged(int value)
    {
        OnPropertyChanged(nameof(CatalogueRepairVisibility));
        OnPropertyChanged(nameof(CatalogueQualityVisibility));
        OnPropertyChanged(nameof(CatalogueOverrideVisibility));
    }

    private async Task LoadCatalogueAsync()
    {
        try
        {
            var catalogue = await _api.GetRepairCatalogueAsync();
            CatalogueServices.Clear();
            foreach (var s in catalogue.Services) CatalogueServices.Add(s);
            CatalogueQualities.Clear();
            foreach (var q in catalogue.Qualities) CatalogueQualities.Add(q);
            CatalogueOverrides.Clear();
            foreach (var o in catalogue.LabourOverrides) CatalogueOverrides.Add(o);
            OverrideService ??= CatalogueServices.FirstOrDefault();
            try
            {
                var doc = await _api.GetQuoteDocumentAsync();
                QuoteValidityDays = doc.ValidityDays.ToString();
                QuoteFooterText = doc.FooterText ?? "";
                if (!string.IsNullOrWhiteSpace(doc.AccentColor))
                    AccentColorHex = doc.AccentColor;
            }
            catch { /* optional */ }
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveQuoteDocumentAsync()
    {
        Info = null; Error = null;
        try
        {
            if (!int.TryParse(QuoteValidityDays.Trim(), out var days) || days < 1)
                throw new InvalidOperationException("Enter quote validity as whole days, e.g. 14.");
            await _api.SaveQuoteDocumentAsync(new
            {
                validityDays = days,
                footerText = QuoteFooterText,
                accentColor = AccentColorHex,
            });
            _theme.ApplyAccent(AccentColorHex);
            Info = "Quote document settings saved.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveCatalogueServiceAsync()
    {
        Info = null; Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(CatalogueServiceName))
                throw new InvalidOperationException("Enter the repair service name.");
            var labourCents = ParseDollarsToCents(CatalogueServiceLabour);
            if (labourCents < 0) throw new InvalidOperationException("Enter labour as dollars, e.g. 80.00.");
            if (!int.TryParse(CatalogueServiceMinutes.Trim(), out var minutes) || minutes < 0)
                throw new InvalidOperationException("Enter estimated minutes.");
            var catalogue = await _api.SaveRepairServiceAsync(new
            {
                id = string.IsNullOrWhiteSpace(EditingCatalogueServiceId) ? null : EditingCatalogueServiceId,
                name = CatalogueServiceName.Trim(),
                labourCents,
                estimatedMinutes = minutes,
                enabled = true,
            });
            ApplyCatalogue(catalogue);
            CatalogueServiceName = "";
            CatalogueServiceLabour = "80.00";
            CatalogueServiceMinutes = "60";
            EditingCatalogueServiceId = null;
            Info = "Repair catalogue service saved.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public void EditCatalogueService(RepairServiceDto service)
    {
        EditingCatalogueServiceId = service.Id;
        CatalogueServiceName = service.Name;
        CatalogueServiceLabour = (service.LabourCents / 100m).ToString("0.00");
        CatalogueServiceMinutes = service.EstimatedMinutes.ToString();
        CatalogueTabIndex = 0;
        Info = $"Editing {service.Name}";
    }

    [RelayCommand]
    private async Task ToggleCatalogueServiceAsync(RepairServiceDto? service)
    {
        if (service is null) return;
        try
        {
            var catalogue = await _api.SaveRepairServiceAsync(new
            {
                id = service.Id,
                name = service.Name,
                description = service.Description,
                deviceCategories = service.DeviceCategories,
                labourCents = service.LabourCents,
                estimatedMinutes = service.EstimatedMinutes,
                warrantyDays = service.WarrantyDays,
                enabled = !service.Enabled,
                sortOrder = service.SortOrder,
                requiresAssessment = service.RequiresAssessment,
                publicQuote = service.PublicQuote,
            });
            ApplyCatalogue(catalogue);
            Info = service.Enabled ? $"Disabled {service.Name}." : $"Enabled {service.Name}.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveCatalogueQualityAsync()
    {
        Info = null; Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(QualityName) || string.IsNullOrWhiteSpace(QualityCode))
                throw new InvalidOperationException("Enter quality name and short code.");
            var catalogue = await _api.SavePartQualityAsync(new
            {
                name = QualityName.Trim(),
                code = QualityCode.Trim(),
                description = QualityDescription.Trim(),
                enabled = true,
            });
            ApplyCatalogue(catalogue);
            QualityName = QualityCode = QualityDescription = "";
            Info = "Part quality saved.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveCatalogueOverrideAsync()
    {
        Info = null; Error = null;
        try
        {
            if (OverrideService is null) throw new InvalidOperationException("Pick a repair service for the override.");
            if (string.IsNullOrWhiteSpace(OverrideBrand)) throw new InvalidOperationException("Enter a brand.");
            var labourCents = ParseDollarsToCents(OverrideLabour);
            if (labourCents < 0) throw new InvalidOperationException("Enter labour as dollars.");
            var catalogue = await _api.SaveLabourOverrideAsync(new
            {
                serviceId = OverrideService.Id,
                brand = OverrideBrand.Trim(),
                model = OverrideModel.Trim(),
                labourCents,
            });
            ApplyCatalogue(catalogue);
            OverrideModel = "";
            Info = "Device labour override saved.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private void ApplyCatalogue(RepairCatalogueDto catalogue)
    {
        CatalogueServices.Clear();
        foreach (var s in catalogue.Services) CatalogueServices.Add(s);
        CatalogueQualities.Clear();
        foreach (var q in catalogue.Qualities) CatalogueQualities.Add(q);
        CatalogueOverrides.Clear();
        foreach (var o in catalogue.LabourOverrides) CatalogueOverrides.Add(o);
    }

    [RelayCommand]
    private async Task LoadSmsTemplatesAsync()
    {
        try
        {
            var templates = await _api.GetSmsTemplatesAsync();
            SmsQuote = templates.Quote;
            SmsParts = templates.PartsDelay;
            SmsReady = templates.Ready;
            SmsEta = string.IsNullOrWhiteSpace(templates.EtaUpdate)
                ? "{{shop}}: ETA update for {{number}} ({{device}}) — {{wait}}{{eta}}."
                : templates.EtaUpdate;
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveSmsTemplatesAsync()
    {
        try
        {
            await _api.SaveSmsTemplatesAsync(new { quote = SmsQuote, parts_delay = SmsParts, ready = SmsReady, eta_update = SmsEta });
            Info = "SMS templates saved.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [ObservableProperty] private string faultChipsText = "";

    [RelayCommand]
    private async Task LoadFaultChipsAsync()
    {
        try
        {
            var chips = await _api.GetFaultChipsAsync();
            FaultChipsText = string.Join(", ", chips.Chips);
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveFaultChipsAsync()
    {
        try
        {
            var chips = FaultChipsText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var saved = await _api.SaveFaultChipsAsync(chips);
            FaultChipsText = string.Join(", ", saved.Chips);
            Info = "Fault chips saved for New ticket.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SavePricingAsync()
    {
        Info = null; Error = null;
        try
        {
            if (!decimal.TryParse(MarkupPercent.Trim(), out var markup))
                throw new InvalidOperationException("Enter the shop markup percent, e.g. 10.");
            var labourCents = ParseDollarsToCents(DefaultLabour);
            if (labourCents < 0) throw new InvalidOperationException("Enter default labour as dollars, e.g. 50.00.");
            var markupBps = (int)Math.Round(markup * 100m);
            await _api.SavePricingAsync(new
            {
                shopMarkupBps = markupBps,
                defaultMarkupBps = markupBps,
                gstRegistered = GstRegistered,
                gstRateBps = 1000,
                defaultLabourCents = labourCents,
            });
            var feeCents = ParseDollarsToCents(DiagnosticFee);
            if (feeCents < 0) throw new InvalidOperationException("Enter the diagnostic fee as dollars.");
            await _api.SaveDiagnosticAsync(new
            {
                feeCents,
                policy = DiagnosticPolicyIndex == 1 ? "keep_separate" : "apply_to_repair",
            });
            Info = "Pricing and diagnostic fee saved.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveSmsIntegrationAsync()
    {
        Info = null; Error = null;
        try
        {
            var result = await _api.SaveSmsIntegrationAsync(new
            {
                provider = SmsProviderIndex == 1 ? "twilio" : "generic",
                apiUrl = SmsApiUrl.Trim(),
                apiKey = string.IsNullOrWhiteSpace(SmsApiKey) ? null : SmsApiKey.Trim(),
                from = SmsFrom.Trim(),
                accountSid = SmsAccountSid.Trim(),
            });
            ApplyIntegrations(result);
            Info = result.Sms.Configured
                ? "SMS provider keys saved. Quote / ready messages will submit to the provider."
                : "SMS settings saved. Messages stay simulated until an API key is set.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ClearSmsKeyAsync()
    {
        Info = null; Error = null;
        try
        {
            var result = await _api.SaveSmsIntegrationAsync(new { clearKey = true });
            ApplyIntegrations(result);
            Info = "SMS API key cleared. Messages are simulated again.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveImeiIntegrationAsync()
    {
        Info = null; Error = null;
        try
        {
            var result = await _api.SaveImeiIntegrationAsync(new
            {
                apiUrl = ImeiApiUrl.Trim(),
                apiKey = string.IsNullOrWhiteSpace(ImeiApiKey) ? null : ImeiApiKey.Trim(),
            });
            ApplyIntegrations(result);
            Info = result.Imei.Configured
                ? "IMEI lookup keys saved. Use Lookup on new tickets."
                : "IMEI settings saved. Add both URL and key to enable lookup.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ClearImeiKeyAsync()
    {
        Info = null; Error = null;
        try
        {
            var result = await _api.SaveImeiIntegrationAsync(new { clearKey = true });
            ApplyIntegrations(result);
            Info = "IMEI lookup key cleared.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveServiceAsync()
    {
        Info = null; Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(ServiceDeviceModel) || string.IsNullOrWhiteSpace(ServiceRepairType))
                throw new InvalidOperationException("Enter the device model and repair type.");
            var labourCents = ParseDollarsToCents(ServiceLabour);
            if (labourCents < 0) throw new InvalidOperationException("Enter labour as dollars, e.g. 129.00.");
            if (!int.TryParse(ServiceMinutes.Trim(), out var minutes) || minutes < 0)
                throw new InvalidOperationException("Enter estimated minutes as a whole number.");
            await _api.SavePresetAsync(new
            {
                id = string.IsNullOrWhiteSpace(EditingServiceId) ? null : EditingServiceId,
                deviceModel = ServiceDeviceModel.Trim(),
                repairType = ServiceRepairType.Trim(),
                partGrade = ServicePartGrade.Trim(),
                labourCents,
                estimatedMinutes = minutes,
            });
            ServiceDeviceModel = ServiceRepairType = ServicePartGrade = ServiceLabour = "";
            ServiceMinutes = "45";
            EditingServiceId = null;
            Info = "Repair service saved.";
            var presets = await _api.GetPresetsAsync();
            ServicePresets.Clear();
            foreach (var p in presets.Presets) ServicePresets.Add(p);
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public void EditService(PresetDto preset)
    {
        EditingServiceId = preset.Id;
        ServiceDeviceModel = preset.DeviceModel;
        ServiceRepairType = preset.RepairType;
        ServicePartGrade = preset.PartGrade ?? "";
        ServiceLabour = (preset.LabourCents / 100m).ToString("0.00");
        ServiceMinutes = preset.EstimatedMinutes.ToString();
        Info = $"Editing {preset.DeviceModel} · {preset.RepairType}";
    }

    [RelayCommand]
    private void CancelEditService()
    {
        EditingServiceId = null;
        ServiceDeviceModel = ServiceRepairType = ServicePartGrade = ServiceLabour = "";
        ServiceMinutes = "45";
        Info = null;
    }

    [RelayCommand]
    private async Task DeleteServiceAsync(PresetDto? preset)
    {
        if (preset is null) return;
        Info = null; Error = null;
        try
        {
            await _api.DeletePresetAsync(preset.Id);
            if (EditingServiceId == preset.Id) CancelEditService();
            Info = $"Removed {preset.DeviceModel} · {preset.RepairType}.";
            var presets = await _api.GetPresetsAsync();
            ServicePresets.Clear();
            foreach (var p in presets.Presets) ServicePresets.Add(p);
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private static long ParseDollarsToCents(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return -1;
        var text = raw.Trim().Replace("$", "", StringComparison.Ordinal).Replace("A", "", StringComparison.OrdinalIgnoreCase);
        if (!decimal.TryParse(text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var dollars)
            && !decimal.TryParse(text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.CurrentCulture, out dollars))
            return -1;
        return (long)Math.Round(dollars * 100m, MidpointRounding.AwayFromZero);
    }

    [RelayCommand]
    private async Task SaveSquareKeysAsync()
    {
        Info = null; Error = null;
        try
        {
            var result = await _api.SaveSquareIntegrationAsync(new
            {
                accessToken = string.IsNullOrWhiteSpace(SquareAccessToken) ? null : SquareAccessToken.Trim(),
                locationId = SquareLocationId.Trim(),
                environment = SquareEnvironmentIndex == 1 ? "production" : "sandbox",
            });
            ApplySquareStatus(result);
            Info = result.Configured
                ? "Square keys saved. Verify the account, then pair the Terminal."
                : "Square settings saved. Add an access token to go live.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ClearSquareTokenAsync()
    {
        Info = null; Error = null;
        try
        {
            var result = await _api.SaveSquareIntegrationAsync(new { clearToken = true });
            ApplySquareStatus(result);
            Info = "Square access token cleared.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task VerifySquareAsync()
    {
        Info = null; Error = null;
        try
        {
            await _api.VerifySquareAsync();
            await LoadSquareAsync();
            Info = "Square account verified.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task PairSquareTerminalAsync()
    {
        Info = null; Error = null;
        try
        {
            var name = string.IsNullOrWhiteSpace(SquareDeviceName) ? "Front counter" : SquareDeviceName.Trim();
            var result = await _api.PairSquareTerminalAsync(name);
            SquarePairMessage = result.Message ?? $"Code {result.Code}";
            Info = SquarePairMessage;
            await LoadSquareAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task RefreshSquarePairingAsync()
    {
        Info = null; Error = null;
        try
        {
            var status = await _api.RefreshSquarePairingAsync();
            ApplySquareStatus(status);
            Info = "Pairing status refreshed.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task RecordSquareTerminalTestAsync()
    {
        Info = null; Error = null;
        try
        {
            await _api.RecordSquareTerminalTestedAsync();
            await LoadSquareAsync();
            Info = "Physical Terminal test recorded. Live Terminal can turn on.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [ObservableProperty] private bool trainingModeEnabled;
    [ObservableProperty] private string trainingBannerText =
        "TRAINING MODE — demonstration data only. Live payments and customer messages are disabled.";
    [ObservableProperty] private string trainingBannerNote = "";
    public Visibility TrainingBannerVisibility => TrainingModeEnabled ? Visibility.Visible : Visibility.Collapsed;
    partial void OnTrainingModeEnabledChanged(bool value)
    {
        OnPropertyChanged(nameof(TrainingBannerVisibility));
        TrainingBannerNote = value
            ? (string.IsNullOrWhiteSpace(TrainingBannerText)
                ? "TRAINING MODE — live payments, SMS, and email are disabled."
                : TrainingBannerText.Trim())
            : "";
    }

    private async Task LoadTrainingModeAsync()
    {
        try
        {
            var mode = await _api.GetTrainingModeAsync();
            ApplyTrainingMode(mode);
        }
        catch { /* optional on older servers */ }
    }

    private void ApplyTrainingMode(TrainingModeDto mode)
    {
        TrainingModeEnabled = mode.Enabled;
        TrainingBannerText = string.IsNullOrWhiteSpace(mode.BannerText)
            ? "TRAINING MODE — demonstration data only. Live payments and customer messages are disabled."
            : mode.BannerText;
        TrainingBannerNote = mode.Enabled
            ? (string.IsNullOrWhiteSpace(TrainingBannerText)
                ? "TRAINING MODE — live payments, SMS, and email are disabled."
                : TrainingBannerText.Trim())
            : "";
    }

    [RelayCommand]
    private async Task SaveTrainingModeAsync()
    {
        Info = null; Error = null;
        try
        {
            var saved = await _api.SaveTrainingModeAsync(new
            {
                enabled = TrainingModeEnabled,
                bannerText = TrainingBannerText.Trim(),
            });
            ApplyTrainingMode(saved);
            Info = saved.Enabled
                ? "Training mode on — live payments, SMS, and email are disabled."
                : "Training mode off.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [ObservableProperty] private string breakEvenFixedCosts = "0.00";
    [ObservableProperty] private string breakEvenPersonalIncome = "0.00";
    [ObservableProperty] private string breakEvenAverageSell = "197.00";
    [ObservableProperty] private string breakEvenAverageParts = "120.00";
    [ObservableProperty] private string breakEvenContribution = "65.00";
    [ObservableProperty] private int breakEvenScenarioIndex;
    [ObservableProperty] private string breakEvenSummary = "Load planning figures to see break-even.";
    [ObservableProperty] private string breakEvenProgress = "";
    [ObservableProperty] private string breakEvenEstimateLabel = "";

    private async Task LoadBreakEvenAsync()
    {
        try
        {
            var dash = await _api.GetBreakEvenAsync();
            ApplyBreakEvenDashboard(dash);
        }
        catch { /* optional on older servers */ }
    }

    private void ApplyBreakEvenAssumptions(BreakEvenAssumptionsDto a)
    {
        BreakEvenFixedCosts = CentsToDollars(a.MonthlyFixedCostsCents);
        BreakEvenPersonalIncome = CentsToDollars(a.DesiredPersonalIncomeCents);
        BreakEvenAverageSell = CentsToDollars(a.AverageRepairSellCents);
        BreakEvenAverageParts = CentsToDollars(a.AveragePartsCostCents);
        BreakEvenContribution = CentsToDollars(a.DesiredContributionPerRepairCents);
        BreakEvenScenarioIndex = string.Equals(a.Scenario, "retail_store", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
    }

    private void ApplyBreakEvenCalculation(BreakEvenCalculationDto calc, BreakEvenLiveDto? live = null)
    {
        BreakEvenEstimateLabel = string.IsNullOrWhiteSpace(calc.EstimateLabel)
            ? "Estimate based on configured assumptions — not guaranteed results."
            : calc.EstimateLabel;
        var repairs = calc.RepairsNeededPerMonth is null
            ? "Set contribution or average sell/parts to estimate repairs needed."
            : $"{calc.RepairsNeededPerMonth} repairs/month at {Money.Aud(calc.ContributionPerRepairCents)} contribution.";
        BreakEvenSummary =
            $"Weekly break-even {Money.Aud(calc.WeeklyBreakEvenRevenueCents)}"
            + $" · monthly {Money.Aud(calc.MonthlyBreakEvenRevenueCents)}"
            + $" · {repairs}";
        if (live is null)
        {
            BreakEvenProgress = "";
            return;
        }
        var pct = live.ProgressToBreakEven is null
            ? "n/a"
            : $"{live.ProgressToBreakEven.Value * 100:0.#}%";
        BreakEvenProgress =
            $"This month {Money.Aud(live.MonthRevenueCents)} toward break-even ({pct})."
            + (string.IsNullOrWhiteSpace(live.Note) ? "" : $" {live.Note}");
    }

    private void ApplyBreakEvenDashboard(BreakEvenDashboardDto dash)
    {
        ApplyBreakEvenAssumptions(dash.Assumptions);
        ApplyBreakEvenCalculation(dash.Calculation, dash.Live);
    }

    [ObservableProperty] private int retentionCustomerInactiveYears = 7;
    [ObservableProperty] private int retentionDevicePhotosDays = 365;
    [ObservableProperty] private int retentionRemovePasscodesDays = 14;
    [ObservableProperty] private bool retentionSoftDeleteCustomers = true;
    [ObservableProperty] private string retentionPolicyNote =
        "Financial, warranty, and audit records are retained regardless of these timers.";

    private async Task LoadRetentionPolicyAsync()
    {
        try
        {
            var policy = await _api.GetRetentionPolicyAsync();
            ApplyRetentionPolicy(policy);
        }
        catch { /* optional on older servers */ }
    }

    private void ApplyRetentionPolicy(RetentionPolicyDto policy)
    {
        RetentionCustomerInactiveYears = policy.CustomerInactiveYears;
        RetentionDevicePhotosDays = policy.DevicePhotosDaysAfterHandover;
        RetentionRemovePasscodesDays = policy.RemoveDevicePasscodesDaysAfterHandover;
        RetentionSoftDeleteCustomers = policy.SoftDeleteCustomers;
        RetentionPolicyNote = string.IsNullOrWhiteSpace(policy.Note)
            ? "Financial, warranty, and audit records are never auto-deleted. Confirm timers with your accountant."
            : policy.Note;
    }

    [RelayCommand]
    private async Task SaveRetentionPolicyAsync()
    {
        Info = null; Error = null;
        try
        {
            if (RetentionCustomerInactiveYears < 1 || RetentionCustomerInactiveYears > 30)
                throw new InvalidOperationException("Inactive customer retention must be between 1 and 30 years.");
            if (RetentionDevicePhotosDays < 30 || RetentionDevicePhotosDays > 3650)
                throw new InvalidOperationException("Photo retention must be between 30 and 3650 days.");
            if (RetentionRemovePasscodesDays < 1 || RetentionRemovePasscodesDays > 180)
                throw new InvalidOperationException("Passcode removal must be between 1 and 180 days after handover.");
            var saved = await _api.SaveRetentionPolicyAsync(new
            {
                customerInactiveYears = RetentionCustomerInactiveYears,
                devicePhotosDaysAfterHandover = RetentionDevicePhotosDays,
                removeDevicePasscodesDaysAfterHandover = RetentionRemovePasscodesDays,
                softDeleteCustomers = RetentionSoftDeleteCustomers,
            });
            ApplyRetentionPolicy(saved);
            Info = "Retention policy saved. Financial, warranty, and audit records are still kept.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveBreakEvenAsync()
    {
        Info = null; Error = null;
        try
        {
            var fixedCosts = ParseDollarsToCents(BreakEvenFixedCosts);
            var personal = ParseDollarsToCents(BreakEvenPersonalIncome);
            var sell = ParseDollarsToCents(BreakEvenAverageSell);
            var parts = ParseDollarsToCents(BreakEvenAverageParts);
            var contribution = ParseDollarsToCents(BreakEvenContribution);
            if (fixedCosts < 0 || personal < 0 || sell < 0 || parts < 0 || contribution < 0)
                throw new InvalidOperationException("Enter dollar amounts for break-even fields (e.g. 6500.00).");
            var saved = await _api.SaveBreakEvenAsync(new
            {
                monthlyFixedCostsCents = fixedCosts,
                desiredPersonalIncomeCents = personal,
                averageRepairSellCents = sell,
                averagePartsCostCents = parts,
                desiredContributionPerRepairCents = contribution,
                scenario = BreakEvenScenarioIndex == 1 ? "retail_store" : "home_workshop",
            });
            ApplyBreakEvenAssumptions(saved.Assumptions);
            ApplyBreakEvenCalculation(saved.Calculation);
            await LoadBreakEvenAsync();
            Info = "Break-even assumptions saved.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [ObservableProperty] private bool websiteIntegrationEnabled;
    [ObservableProperty] private bool websitePublishEstimates;
    [ObservableProperty] private bool websitePublishBuyback;
    [ObservableProperty] private bool websitePublishBookings;
    [ObservableProperty] private bool websitePublishContact = true;
    [ObservableProperty] private bool websitePublishRefurb;
    [ObservableProperty] private string websiteTokenHint = "No integration token yet.";
    [ObservableProperty] private string websitePlainToken = "";
    [ObservableProperty] private string websiteWebhookUrl = "";
    public Visibility WebsitePlainTokenVisibility =>
        string.IsNullOrWhiteSpace(WebsitePlainToken) ? Visibility.Collapsed : Visibility.Visible;
    partial void OnWebsitePlainTokenChanged(string value) =>
        OnPropertyChanged(nameof(WebsitePlainTokenVisibility));

    private async Task LoadWebsiteIntegrationAsync()
    {
        try
        {
            var settings = await _api.GetWebsiteIntegrationAsync();
            ApplyWebsiteIntegration(settings, plainToken: null);
        }
        catch { /* optional on older servers */ }
    }

    private void ApplyWebsiteIntegration(WebsiteIntegrationSettingsDto settings, string? plainToken)
    {
        WebsiteIntegrationEnabled = settings.Enabled;
        WebsitePublishEstimates = settings.PublishEstimates;
        WebsitePublishBuyback = settings.PublishBuybackEstimates;
        WebsitePublishBookings = settings.PublishBookings;
        WebsitePublishContact = settings.PublishContact;
        WebsitePublishRefurb = settings.PublishRefurbListings;
        WebsiteWebhookUrl = settings.WebhookUrl ?? "";
        WebsiteTokenHint = string.IsNullOrWhiteSpace(settings.TokenHint)
            ? "No integration token yet — rotate to create one."
            : $"Token: {settings.TokenHint}";
        WebsitePlainToken = plainToken ?? "";
    }

    [RelayCommand]
    private async Task SaveWebsiteIntegrationAsync()
    {
        Info = null; Error = null;
        try
        {
            var result = await _api.SaveWebsiteIntegrationAsync(new
            {
                enabled = WebsiteIntegrationEnabled,
                publishEstimates = WebsitePublishEstimates,
                publishBuybackEstimates = WebsitePublishBuyback,
                publishBookings = WebsitePublishBookings,
                publishContact = WebsitePublishContact,
                publishRefurbListings = WebsitePublishRefurb,
                webhookUrl = WebsiteWebhookUrl.Trim(),
            });
            ApplyWebsiteIntegration(result.Settings, result.PlainToken);
            Info = "Website integration saved.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task RotateWebsiteTokenAsync()
    {
        Info = null; Error = null;
        try
        {
            var result = await _api.SaveWebsiteIntegrationAsync(new
            {
                enabled = WebsiteIntegrationEnabled,
                publishEstimates = WebsitePublishEstimates,
                publishBuybackEstimates = WebsitePublishBuyback,
                publishBookings = WebsitePublishBookings,
                publishContact = WebsitePublishContact,
                publishRefurbListings = WebsitePublishRefurb,
                webhookUrl = WebsiteWebhookUrl.Trim(),
                rotateToken = true,
            });
            ApplyWebsiteIntegration(result.Settings, result.PlainToken);
            Info = string.IsNullOrWhiteSpace(result.PlainToken)
                ? "Integration token rotated."
                : "New integration token created — copy it now; it will not be shown again.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private async Task LoadRolesCatalogueAsync()
    {
        var roles = await _api.GetRolesAsync();
        RoleGuide.Clear();
        foreach (var role in roles.Roles)
        {
            if (role.Role is "admin" or "manager" or "counter" or "technician"
                or "inventory" or "accounts" or "trainee" or "owner")
                RoleGuide.Add(role);
        }
        if (RoleGuide.Count > 0)
        {
            RolesHelp = string.Join("\n", RoleGuide.Select(r =>
                $"{char.ToUpper(r.Role[0])}{r.Role[1..]} — {r.Summary}"));
        }
        _delegatablePermissions = roles.DelegatablePermissions?.ToList() ?? new List<string>();
        CustomRoles.Clear();
        foreach (var custom in roles.CustomRoles) CustomRoles.Add(custom);
        RebuildPermissionEdits(roles.PermissionCatalogue);
        if (!string.IsNullOrWhiteSpace(SelectedCustomRoleId))
        {
            var selected = CustomRoles.FirstOrDefault(r => r.Id == SelectedCustomRoleId);
            if (selected is not null) ApplyCustomRoleEditor(selected);
        }
    }

    private void RebuildPermissionEdits(IReadOnlyList<string>? catalogue)
    {
        var perms = (catalogue is { Count: > 0 } ? catalogue : _delegatablePermissions).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        PermissionEdits.Clear();
        foreach (var permission in perms.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            var canEdit = _delegatablePermissions.Count == 0 ||
                          _delegatablePermissions.Contains(permission, StringComparer.OrdinalIgnoreCase);
            PermissionEdits.Add(new PermissionEditRow
            {
                Permission = permission,
                CanEdit = canEdit,
            });
        }
    }

    private void ApplyCustomRoleEditor(CustomRoleDto role)
    {
        SelectedCustomRoleId = role.Id;
        EditCustomRoleName = role.Name;
        EditCustomRoleSummary = role.Summary;
        EditCustomRoleBaseIndex = PersonRow.IndexForRole(role.BaseRole);
        foreach (var row in PermissionEdits)
        {
            row.GrantExtra = role.Grants.Contains(row.Permission, StringComparer.OrdinalIgnoreCase);
            row.DenyBase = role.Denies.Contains(row.Permission, StringComparer.OrdinalIgnoreCase);
        }
    }

    [RelayCommand]
    private void BeginNewCustomRole()
    {
        SelectedCustomRoleId = null;
        EditCustomRoleName = "";
        EditCustomRoleSummary = "";
        EditCustomRoleBaseIndex = 0;
        foreach (var row in PermissionEdits)
        {
            row.GrantExtra = false;
            row.DenyBase = false;
        }
        Info = "New custom role — pick a base role, then grant extra permissions or deny base ones.";
    }

    [RelayCommand]
    private async Task SaveCustomRoleAsync()
    {
        Info = null; Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(EditCustomRoleName)) throw new InvalidOperationException("Enter a role name.");
            var baseRole = PersonRow.RoleForIndex(EditCustomRoleBaseIndex);
            var grants = PermissionEdits.Where(p => p.GrantExtra).Select(p => p.Permission).ToList();
            var denies = PermissionEdits.Where(p => p.DenyBase).Select(p => p.Permission).ToList();
            var body = new
            {
                name = EditCustomRoleName.Trim(),
                summary = EditCustomRoleSummary.Trim(),
                baseRole,
                grants,
                denies,
            };
            CustomRoleDto saved;
            if (string.IsNullOrWhiteSpace(SelectedCustomRoleId))
                saved = await _api.CreateCustomRoleAsync(body);
            else
                saved = await _api.UpdateCustomRoleAsync(SelectedCustomRoleId, body);
            Info = $"Saved custom role {saved.Name}.";
            await LoadRolesCatalogueAsync();
            ApplyCustomRoleEditor(saved);
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task DuplicateCustomRoleAsync(CustomRoleDto? role)
    {
        if (role is null) return;
        Info = null; Error = null;
        try
        {
            var copy = await _api.DuplicateCustomRoleAsync(role.Id);
            Info = $"Duplicated as {copy.Name}.";
            await LoadRolesCatalogueAsync();
            ApplyCustomRoleEditor(copy);
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task DeleteCustomRoleAsync(CustomRoleDto? role)
    {
        if (role is null) return;
        Info = null; Error = null;
        try
        {
            await _api.DeleteCustomRoleAsync(role.Id);
            if (SelectedCustomRoleId == role.Id) BeginNewCustomRole();
            Info = $"Deleted {role.Name}.";
            await LoadRolesCatalogueAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private void SelectCustomRole(CustomRoleDto? role)
    {
        if (role is null) return;
        ApplyCustomRoleEditor(role);
    }

    private void LoadShortcutBindings()
    {
        ShortcutBindings.Clear();
        foreach (var def in _shortcuts.Definitions)
        {
            ShortcutBindings.Add(new ShortcutBindingRow
            {
                Action = def.Action,
                Label = def.Label,
                Rebindable = def.Rebindable,
                EffectiveBinding = _shortcuts.DisplayBinding(def.Action),
                KeyIndex = ShortcutBindingRow.IndexForBinding(_shortcuts.EffectiveBinding(def.Action)),
            });
        }
    }

    [RelayCommand]
    private void SaveShortcutBindings()
    {
        Info = null; Error = null;
        try
        {
            foreach (var row in ShortcutBindings)
            {
                if (!row.Rebindable) continue;
                var binding = ShortcutBindingRow.BindingForIndex(row.KeyIndex);
                _shortcuts.SetOverride(row.Action, binding);
            }
            LoadShortcutBindings();
            Info = "Keyboard shortcuts saved on this PC.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private void ResetShortcutBindings()
    {
        _shortcuts.ResetAll();
        LoadShortcutBindings();
        Info = "Keyboard shortcuts reset to defaults on this PC.";
    }

    private static string CentsToDollars(long cents) => (cents / 100m).ToString("0.00");

    private static string BuildConnectionSummary(string? shop, string? url)
    {
        var name = string.IsNullOrWhiteSpace(shop) || shop == "TechBench NQ" ? "Workshop" : shop;
        return $"{name} · {url ?? ClientBrand.DefaultServerUrl}";
    }
}

public partial class PrintCenterViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly IAppSettingsStore _settings;
    public PrintCenterViewModel(ApiClient api, IAppSettingsStore settings)
    {
        _api = api;
        _settings = settings;
        QuotePrinter = settings.QuotePrinter ?? "";
        InvoicePrinter = settings.InvoicePrinter ?? "";
        LabelPrinter = settings.LabelPrinter ?? "";
        ReceiptPrinter = settings.ReceiptPrinter ?? "";
        DefaultPrinter = settings.DefaultPrinter ?? "";
        PreferPrintDialog = settings.PreferPrintDialog;
    }

    public ObservableCollection<PrintQueueItemDto> Items { get; } = new();
    public ObservableCollection<PrintHistoryItemDto> History { get; } = new();
    [ObservableProperty] private string jobIdOrNumber = "";
    [ObservableProperty] private string quotePrinter = "";
    [ObservableProperty] private string invoicePrinter = "";
    [ObservableProperty] private string labelPrinter = "";
    [ObservableProperty] private string receiptPrinter = "";
    [ObservableProperty] private string defaultPrinter = "";
    [ObservableProperty] private bool preferPrintDialog;
    [ObservableProperty] private string printHealth = "";
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;
    [ObservableProperty] private bool busy;

    [RelayCommand]
    private async Task LoadAsync()
    {
        Busy = true; Error = null;
        try
        {
            PrintHealth = LabelPrint.PrintHealthSummary();
            var queue = await _api.GetPrintQueueAsync();
            Items.Clear();
            foreach (var item in queue.Items) Items.Add(item);
            try
            {
                var history = await _api.GetPrintHistoryAsync();
                History.Clear();
                foreach (var item in history.Items) History.Add(item);
            }
            catch { /* older servers */ }
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { Busy = false; }
    }

    [RelayCommand]
    private void SavePrinterSettings()
    {
        _settings.QuotePrinter = QuotePrinter;
        _settings.InvoicePrinter = InvoicePrinter;
        _settings.LabelPrinter = LabelPrinter;
        _settings.ReceiptPrinter = ReceiptPrinter;
        _settings.DefaultPrinter = DefaultPrinter;
        _settings.PreferPrintDialog = PreferPrintDialog;
        Info = "Workstation printer settings saved on this PC only.";
    }

    [RelayCommand]
    private void ResetPrinterSettings()
    {
        QuotePrinter = InvoicePrinter = LabelPrinter = ReceiptPrinter = DefaultPrinter = "";
        PreferPrintDialog = false;
        SavePrinterSettings();
        Info = "Printer assignments cleared.";
    }

    [RelayCommand]
    private async Task RetryAsync(PrintQueueItemDto? item)
    {
        if (item is null) return;
        try
        {
            await _api.MarkPrintAsync(item.Id, "queued");
            Info = $"Re-queued {item.Label}.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task CancelAsync(PrintQueueItemDto? item)
    {
        if (item is null) return;
        try
        {
            await _api.MarkPrintAsync(item.Id, "cancelled");
            Info = $"Cancelled {item.Label}.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ClearPendingAsync()
    {
        try
        {
            await _api.ClearPendingPrintsAsync();
            Info = "Cleared queued and failed print jobs.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task QueueJobLabelAsync() => await QueueForJobAsync("label", "label.pdf", "Job label");

    [RelayCommand]
    private async Task QueueTestLabelAsync() => await QueueForJobAsync("label", "test-label.pdf", "Test label");

    [RelayCommand]
    private async Task QueueQuoteAsync() => await QueueForJobAsync("a4", "quote.pdf", "Quote");

    [RelayCommand]
    private async Task QueueInvoiceAsync() => await QueueForJobAsync("invoice", "invoice.pdf", "Invoice");

    [RelayCommand]
    private async Task QueueReceiptAsync() => await QueueForJobAsync("receipt", "receipt.pdf", "Receipt");

    private async Task QueueForJobAsync(string kind, string file, string label)
    {
        Info = null; Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(JobIdOrNumber))
                throw new InvalidOperationException("Enter a job number or open a ticket first.");
            var id = JobIdOrNumber.Trim();
            await _api.EnqueuePrintAsync(kind, $"/api/jobs/{Uri.EscapeDataString(id)}/{file}", label, id);
            Info = $"{label} queued. The print worker will send it to Windows.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}

public partial class ShiftViewModel : ObservableObject
{
    private readonly ApiClient _api;
    public ShiftViewModel(ApiClient api) => _api = api;
    public ObservableCollection<ShiftStepItem> Steps { get; } = new();
    public ObservableCollection<HandoffNoteDto> Handoffs { get; } = new();
    public ObservableCollection<CounterScriptDto> Scripts { get; } = new();
    [ObservableProperty] private string kind = "open";
    [ObservableProperty] private string title = "Open shift";
    [ObservableProperty] private string handoffDraft = "";
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;

    [RelayCommand]
    private async Task LoadOpenAsync() => await LoadAsync("open");

    [RelayCommand]
    private async Task LoadCloseAsync() => await LoadAsync("close");

    private async Task LoadAsync(string kind)
    {
        Kind = kind;
        Title = kind == "open" ? "Open shift" : "Close shift";
        try
        {
            var shift = await _api.GetShiftAsync(kind);
            Steps.Clear();
            foreach (var step in shift.Steps) Steps.Add(new ShiftStepItem { Label = step });
            Info = kind == "open"
                ? (shift.LastOpenAt is null ? "No open recorded yet." : $"Last open {shift.LastOpenAt}")
                : (shift.LastCloseAt is null ? "No close recorded yet." : $"Last close {shift.LastCloseAt}");
            await LoadBenchExtrasAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private async Task LoadBenchExtrasAsync()
    {
        try
        {
            var handoffs = await _api.GetHandoffsAsync();
            Handoffs.Clear();
            foreach (var note in handoffs.Notes) Handoffs.Add(note);
        }
        catch { /* optional */ }
        try
        {
            var scripts = await _api.GetCounterScriptsAsync();
            Scripts.Clear();
            foreach (var script in scripts.Scripts) Scripts.Add(script);
        }
        catch { /* optional */ }
    }

    [RelayCommand]
    private async Task CompleteAsync()
    {
        try
        {
            var checkedSteps = Steps.Where(s => s.IsChecked).Select(s => s.Label).ToList();
            await _api.CompleteShiftAsync(Kind, checkedSteps);
            Info = Kind == "open" ? "Shift opened." : "Shift closed.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task LeaveHandoffAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(HandoffDraft))
                throw new InvalidOperationException("Write a handoff for the next shift.");
            await _api.CreateHandoffAsync(HandoffDraft.Trim());
            HandoffDraft = "";
            Info = "Handoff left for the next tech.";
            await LoadBenchExtrasAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task AckHandoffAsync(string id)
    {
        try
        {
            await _api.AckHandoffAsync(id);
            Info = "Handoff acknowledged.";
            await LoadBenchExtrasAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}

public partial class ShiftStepItem : ObservableObject
{
    public string Label { get; set; } = "";
    [ObservableProperty] private bool isChecked;
}

public partial class QueueViewModel : ObservableObject
{
    private readonly ApiClient _api;
    public QueueViewModel(ApiClient api) => _api = api;
    public ObservableCollection<WalkInDto> WalkIns { get; } = new();
    [ObservableProperty] private string name = "";
    [ObservableProperty] private string phone = "";
    [ObservableProperty] private string device = "";
    [ObservableProperty] private string note = "";
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var result = await _api.GetWalkInsAsync();
            WalkIns.Clear();
            foreach (var row in result.WalkIns) WalkIns.Add(row);
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task AddAsync()
    {
        try
        {
            await _api.CreateWalkInAsync(Name.Trim(), Phone.Trim(), Device.Trim(), Note.Trim());
            Name = Phone = Device = Note = "";
            Info = "Added to the waiting queue.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task ConvertAsync(string id)
    {
        try
        {
            var job = await _api.ConvertWalkInAsync(id);
            Info = $"Opened job {job.Number}.";
            await LoadAsync();
            Converted?.Invoke(job.Id);
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task DismissAsync(string id)
    {
        try { await _api.DismissWalkInAsync(id); await LoadAsync(); }
        catch (Exception ex) { Error = ex.Message; }
    }

    public Action<string>? Converted { get; set; }
}

public partial class CalendarViewModel : ObservableObject
{
    private readonly ApiClient _api;
    public CalendarViewModel(ApiClient api) => _api = api;
    public ObservableCollection<AppointmentDto> Appointments { get; } = new();
    public ObservableCollection<AgendaJobDto> Jobs { get; } = new();
    [ObservableProperty] private string day = DateTime.Now.ToString("yyyy-MM-dd");
    [ObservableProperty] private string newName = "";
    [ObservableProperty] private string newPhone = "";
    [ObservableProperty] private string newDevice = "";
    [ObservableProperty] private string newFault = "General check";
    [ObservableProperty] private string newStartsAt = "";
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;

    [RelayCommand]
    private async Task LoadAsync()
    {
        Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(NewStartsAt))
                NewStartsAt = $"{Day}T09:00:00+10:00";
            var agenda = await _api.GetAgendaAsync(Day.Trim());
            Appointments.Clear();
            foreach (var a in agenda.Appointments) Appointments.Add(a);
            Jobs.Clear();
            foreach (var j in agenda.Jobs) Jobs.Add(j);
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task BookAsync()
    {
        Info = null; Error = null;
        try
        {
            var device = NewDevice.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            await _api.CreateAppointmentAsync(new
            {
                customerName = NewName.Trim(),
                customerPhone = NewPhone.Trim(),
                deviceType = "phone",
                brand = device.Length > 0 ? device[0] : "Unknown",
                model = device.Length > 1 ? device[1] : (device.Length > 0 ? device[0] : "Device"),
                fault = NewFault.Trim(),
                startsAt = NewStartsAt.Trim(),
                durationMinutes = 30,
            });
            Info = "Appointment booked.";
            NewName = NewPhone = NewDevice = "";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ConvertAsync(AppointmentDto? appt)
    {
        if (appt is null) return;
        try
        {
            await _api.ConvertAppointmentAsync(appt.Id);
            Info = "Checked in — open Tickets for the new job.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task CancelAsync(AppointmentDto? appt)
    {
        if (appt is null) return;
        try
        {
            await _api.CancelAppointmentAsync(appt.Id);
            Info = "Appointment cancelled.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}

public partial class TechBoardViewModel : ObservableObject
{
    private readonly ApiClient _api;
    public TechBoardViewModel(ApiClient api) => _api = api;
    public ObservableCollection<TechWorkloadDto> Techs { get; } = new();
    public ObservableCollection<TechJobDto> Unassigned { get; } = new();
    public ObservableCollection<RosterStaffDto> Roster { get; } = new();
    [ObservableProperty] private string assignJobId = "";
    [ObservableProperty] private string? selectedTechId;
    [ObservableProperty] private string rosterDay = "";
    [ObservableProperty] private string rosterUserId = "";
    [ObservableProperty] private string rosterStation = "bench";
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;

    [RelayCommand]
    private async Task LoadAsync()
    {
        Error = null;
        try
        {
            var board = await _api.GetTechBoardAsync();
            Techs.Clear();
            foreach (var tech in board.Techs) Techs.Add(tech);
            Unassigned.Clear();
            foreach (var job in board.Unassigned) Unassigned.Add(job);
            if (string.IsNullOrWhiteSpace(SelectedTechId) && Techs.Count > 0)
                SelectedTechId = Techs[0].Id;
            try
            {
                var roster = await _api.GetRosterAsync(string.IsNullOrWhiteSpace(RosterDay) ? null : RosterDay.Trim());
                RosterDay = roster.Day;
                Roster.Clear();
                foreach (var s in roster.Staff) Roster.Add(s);
            }
            catch { Roster.Clear(); }
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task AssignAsync()
    {
        Info = null; Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(AssignJobId))
                throw new InvalidOperationException("Enter a job number or id to assign.");
            if (string.IsNullOrWhiteSpace(SelectedTechId))
                throw new InvalidOperationException("Pick a technician.");
            await _api.AssignJobAsync(AssignJobId.Trim(), SelectedTechId);
            Info = "Job assigned.";
            AssignJobId = "";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveRosterAsync()
    {
        Info = null; Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(RosterUserId)) throw new InvalidOperationException("Enter a staff user id.");
            await _api.SetRosterAsync(RosterUserId.Trim(), RosterStation.Trim(), string.IsNullOrWhiteSpace(RosterDay) ? null : RosterDay.Trim());
            Info = "Roster updated.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}

public partial class BoardViewModel : ObservableObject
{
    private readonly ApiClient _api;
    public BoardViewModel(ApiClient api) => _api = api;
    public ObservableCollection<BoardJobDto> Jobs { get; } = new();
    public ObservableCollection<BoardDisplayDto> Displays { get; } = new();
    [ObservableProperty] private string shopName = "";
    [ObservableProperty] private string boardUrl = "";
    [ObservableProperty] private string pickupBoardUrl = "";
    [ObservableProperty] private string benchBoardUrl = "";
    [ObservableProperty] private string pairCode = "";
    [ObservableProperty] private string pairName = "Front TV";
    [ObservableProperty] private bool quietEnabled;
    [ObservableProperty] private string quietStart = "18:00";
    [ObservableProperty] private string quietEnd = "08:00";
    [ObservableProperty] private string quietMessage = "Shop closed — pickups resume at opening.";
    [ObservableProperty] private string quietStatus = "";
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;

    [RelayCommand]
    private async Task LoadAsync()
    {
        Error = null;
        try
        {
            BoardUrl = _api.BoardUrl;
            PickupBoardUrl = _api.BoardLayoutUrl("pickup");
            BenchBoardUrl = _api.BoardLayoutUrl("bench");
            var board = await _api.GetBoardAsync();
            ShopName = board.ShopName;
            Jobs.Clear();
            foreach (var job in board.Jobs) Jobs.Add(job);
            var displays = await _api.GetBoardDisplaysAsync();
            Displays.Clear();
            foreach (var display in displays.Displays) Displays.Add(display);
            try
            {
                var quiet = await _api.GetBoardQuietHoursAsync();
                QuietEnabled = quiet.Enabled;
                QuietStart = quiet.Start;
                QuietEnd = quiet.End;
                QuietMessage = quiet.Message;
                QuietStatus = quiet.Active ? "Quiet hours are active now (ready-only board)." : "Quiet hours off or outside the window.";
            }
            catch { QuietStatus = ""; }
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveQuietHoursAsync()
    {
        Info = null; Error = null;
        try
        {
            var quiet = await _api.SaveBoardQuietHoursAsync(new
            {
                enabled = QuietEnabled,
                start = QuietStart.Trim(),
                end = QuietEnd.Trim(),
                message = QuietMessage.Trim(),
            });
            QuietEnabled = quiet.Enabled;
            QuietStart = quiet.Start;
            QuietEnd = quiet.End;
            QuietMessage = quiet.Message;
            QuietStatus = quiet.Active ? "Quiet hours are active now (ready-only board)." : "Quiet hours saved.";
            Info = "Waiting board quiet hours saved.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task PairAsync()
    {
        Info = null; Error = null;
        try
        {
            var code = PairCode.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(code))
                throw new InvalidOperationException("Enter the WB-XXXX code shown on the waiting board.");
            var display = await _api.PairBoardAsync(code, string.IsNullOrWhiteSpace(PairName) ? null : PairName.Trim());
            PairCode = "";
            Info = display.Paired
                ? $"{display.Name} paired. The Pi will unlock wait times in a few seconds."
                : "Board response received.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task RevokeAsync(BoardDisplayDto? display)
    {
        if (display is null) return;
        Info = null; Error = null;
        try
        {
            await _api.RevokeBoardAsync(display.Id);
            Info = $"{display.Code} unpaired. Open /board on that screen to get a new code.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}

public partial class BayMapViewModel : ObservableObject
{
    private readonly ApiClient _api;
    public BayMapViewModel(ApiClient api) => _api = api;
    public ObservableCollection<TrayCellDto> Trays { get; } = new();
    public ObservableCollection<string> MissingLines { get; } = new();
    [ObservableProperty] private string? error;
    [ObservableProperty] private string? info;
    [ObservableProperty] private string auditId = "";
    [ObservableProperty] private string scanTray = "";
    [ObservableProperty] private string scanJob = "";
    [ObservableProperty] private string auditStatus = "No tray audit running.";

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var result = await _api.GetTraysAsync();
            Trays.Clear();
            foreach (var tray in result.Trays) Trays.Add(tray);
            try
            {
                var latest = await _api.GetLatestTrayAuditAsync();
                if (latest.Audit is { Open: true } open)
                {
                    AuditId = open.Id;
                    AuditStatus = $"Audit open · expected {open.ExpectedCount} · found {open.FoundCount}";
                }
            }
            catch { /* optional */ }
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task StartAuditAsync()
    {
        try
        {
            var started = await _api.StartTrayAuditAsync();
            AuditId = started.Id;
            MissingLines.Clear();
            AuditStatus = $"Audit started · {started.ExpectedCount} trays expected. Scan trays/job numbers.";
            Info = AuditStatus;
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ScanAuditAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(AuditId)) throw new InvalidOperationException("Start a tray audit first.");
            await _api.ScanTrayAuditAsync(
                AuditId,
                string.IsNullOrWhiteSpace(ScanTray) ? null : ScanTray.Trim(),
                string.IsNullOrWhiteSpace(ScanJob) ? null : ScanJob.Trim());
            Info = $"Scanned {ScanTray}{ScanJob}.";
            ScanTray = ScanJob = "";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task FinishAuditAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(AuditId)) throw new InvalidOperationException("Start a tray audit first.");
            var result = await _api.FinishTrayAuditAsync(AuditId);
            AuditStatus = result.SummaryLine;
            Info = result.SummaryLine;
            MissingLines.Clear();
            foreach (var m in result.Missing) MissingLines.Add(m.DisplayLine);
            AuditId = "";
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}

public partial class OwnerHubViewModel : ObservableObject
{
    private readonly ApiClient _api;
    public OwnerHubViewModel(ApiClient api) => _api = api;
    public ObservableCollection<string> Lines { get; } = new();
    public ObservableCollection<UncollectedReviewDto> Reviews { get; } = new();
    public ObservableCollection<string> LostFoundLines { get; } = new();
    public ObservableCollection<string> ReferralLines { get; } = new();
    public ObservableCollection<TradeInDto> OpenTradeIns { get; } = new();
    public ObservableCollection<string> WeeklyLines { get; } = new();
    public ObservableCollection<string> QuoteAnalyticsLines { get; } = new();
    public ObservableCollection<string> CommissionLines { get; } = new();
    public ObservableCollection<string> BackupLines { get; } = new();
    public ObservableCollection<string> RmaLines { get; } = new();
    public ObservableCollection<string> ShopStockLines { get; } = new();
    public ObservableCollection<string> SmsLines { get; } = new();
    [ObservableProperty] private string csvText = "sku,name,cost\nSCR-IP15,iPhone 15 screen,45.00";
    [ObservableProperty] private string countedCash = "";
    [ObservableProperty] private string countedCard = "";
    [ObservableProperty] private string cashNote = "";
    [ObservableProperty] private string cashResult = "";
    [ObservableProperty] private string lostFoundNote = "";
    [ObservableProperty] private string referralHeader = "";
    [ObservableProperty] private string weeklyHeader = "";
    [ObservableProperty] private string quoteAnalyticsHeader = "";
    [ObservableProperty] private string commissionHeader = "";
    [ObservableProperty] private string backupHeader = "";
    [ObservableProperty] private string smsHeader = "";
    [ObservableProperty] private string rmaPartId = "";
    [ObservableProperty] private string rmaReason = "DOA — no image / dead on arrival";
    [ObservableProperty] private string backupUsbPath = "";
    [ObservableProperty] private bool ladderAutoEnabled = true;
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;

    [RelayCommand]
    private async Task LoadAsync()
    {
        Error = null; Lines.Clear();
        try
        {
            var cash = await _api.GetCashUpAsync();
            Lines.Add($"Cash-up {cash.Day}: {Money.Aud(cash.TotalCents)} · {cash.JobsClosed} jobs closed · store credit {Money.Aud(cash.StoreCreditCents)}");
            foreach (var kv in cash.ByMethod)
                Lines.Add($"  {kv.Key}: {Money.Aud(kv.Value)}");

            var dead = await _api.GetDeadStockAsync();
            Lines.Add($"Dead stock: {dead.Parts.Count} part(s) not fitted recently");
            foreach (var part in dead.Parts.Take(8))
                Lines.Add($"  {part.Sku} · {part.Name} · on hand {part.OnHand}");

            var tech = await _api.GetTechThroughputAsync();
            Lines.Add($"Tech throughput ({tech.Days}d)");
            foreach (var row in tech.Completed)
                Lines.Add($"  {(row.Name ?? "Unassigned")}: {row.Jobs} job(s)");
            foreach (var row in tech.Timers)
                Lines.Add($"  {row.Name}: {row.Seconds / 60} bench min");

            var cal = await _api.GetUncollectedCalendarAsync();
            Reviews.Clear();
            foreach (var review in cal.Reviews) Reviews.Add(review);

            var lost = await _api.GetLostFoundAsync();
            LostFoundLines.Clear();
            foreach (var tray in lost.Trays.Take(20)) LostFoundLines.Add(tray.DisplayLine);
            foreach (var note in lost.Notes.Take(8)) LostFoundLines.Add($"Note · {note.Body}");

            try
            {
                var referrals = await _api.GetReferralReportAsync(7);
                ReferralLines.Clear();
                ReferralHeader = $"Referrals last 7 days · {referrals.Total} tickets";
                foreach (var row in referrals.Sources) ReferralLines.Add(row.DisplayLine);
            }
            catch { ReferralHeader = ""; }

            try
            {
                var trades = await _api.GetTradeInsAsync();
                OpenTradeIns.Clear();
                foreach (var row in trades.TradeIns.Where(t => !string.Equals(t.Status, "stocked", StringComparison.OrdinalIgnoreCase)).Take(20))
                    OpenTradeIns.Add(row);
            }
            catch { /* optional */ }

            try
            {
                var weekly = await _api.GetWeeklyReportAsync(7);
                WeeklyHeader = weekly.Summary;
                WeeklyLines.Clear();
                foreach (var b in weekly.Brands.Take(8)) WeeklyLines.Add(b.DisplayLine);
                foreach (var f in weekly.Faults.Take(8)) WeeklyLines.Add(f.DisplayLine);
            }
            catch { WeeklyHeader = ""; }

            try
            {
                var quotes = await _api.GetQuoteAnalyticsAsync();
                QuoteAnalyticsHeader =
                    $"Quotes {quotes.From} → {quotes.To} · issued {quotes.TotalIssued} · accept {quotes.ConversionRate:0.#}%"
                    + $" · accepted {Money.Aud(quotes.AcceptedValueCents)} · outstanding {Money.Aud(quotes.OutstandingValueCents)}";
                QuoteAnalyticsLines.Clear();
                foreach (var row in quotes.TopRepairs.Take(8)) QuoteAnalyticsLines.Add($"Repair · {row.DisplayLine}");
                foreach (var row in quotes.TopDevices.Take(8)) QuoteAnalyticsLines.Add($"Device · {row.DisplayLine}");
            }
            catch { QuoteAnalyticsHeader = ""; }

            try
            {
                var to = DateTime.Now.ToString("yyyy-MM-dd");
                var from = DateTime.Now.AddDays(-7).ToString("yyyy-MM-dd");
                var commission = await _api.GetCommissionAsync(from, to);
                CommissionHeader = $"Commission {commission.From} → {commission.To}";
                CommissionLines.Clear();
                foreach (var s in commission.Staff) CommissionLines.Add(s.DisplayLine);
            }
            catch { CommissionHeader = ""; }

            try
            {
                var sms = await _api.GetSmsHealthAsync();
                SmsHeader = sms.Hint;
                SmsLines.Clear();
                foreach (var m in sms.Recent.Take(12)) SmsLines.Add(m.DisplayLine);
            }
            catch { SmsHeader = ""; }

            try
            {
                var schedule = await _api.GetBackupScheduleAsync();
                BackupUsbPath = schedule.CopyToPath ?? "";
                BackupHeader = schedule.Enabled
                    ? $"Auto backup every {schedule.EveryHours}h · last {schedule.LastRunAt ?? "never"}"
                    : "Scheduled backup off";
                var backups = await _api.GetBackupsAsync();
                BackupLines.Clear();
                foreach (var b in backups.Backups.Take(12)) BackupLines.Add(b.DisplayLine);
            }
            catch { BackupHeader = ""; }

            try
            {
                var rmas = await _api.GetPartRmasAsync();
                RmaLines.Clear();
                foreach (var r in rmas.Rmas.Take(15)) RmaLines.Add(r.DisplayLine);
            }
            catch { /* optional */ }

            try
            {
                var shops = await _api.GetShopStockAsync();
                ShopStockLines.Clear();
                foreach (var s in shops.Shops) ShopStockLines.Add(s.DisplayLine);
            }
            catch { /* optional */ }
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task StockTradeInAsync(string tradeInId)
    {
        try
        {
            var part = await _api.ConvertTradeInToPartAsync(tradeInId);
            Info = $"Trade-in stocked as {part.Sku} · {part.Name}.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task RunBackupAsync()
    {
        try
        {
            await _api.SaveBackupScheduleAsync(true, 24, BackupUsbPath.Trim());
            await _api.CreateBackupNowAsync();
            await _api.RunBackupAsync();
            Info = "Backup written. If a USB/folder path is set, a copy was attempted there.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task RestoreTestLatestAsync()
    {
        try
        {
            var backups = await _api.GetBackupsAsync();
            var latest = backups.Backups.FirstOrDefault();
            if (latest is null || string.IsNullOrWhiteSpace(latest.Id))
                throw new InvalidOperationException("No backups yet — run Backup now first.");
            await _api.RestoreTestAsync(latest.Id);
            Info = $"Restore test OK for {latest.DisplayLine}.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task RunCollectionNudgesAsync()
    {
        try
        {
            await _api.RunCollectionAutoNudgeAsync();
            Info = "Collection auto-nudge pass finished (SMS + contact log for due ready jobs).";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task RunQuoteChaseAsync()
    {
        try
        {
            await _api.RunQuoteExpiryChaseAsync();
            Info = "Quote expiry chase finished (SMS for expired issued quotes).";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SeedDemoAsync()
    {
        try
        {
            var demo = await _api.SeedDemoAsync();
            Info = demo.Message;
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task CreateRmaAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(RmaPartId)) throw new InvalidOperationException("Enter a part id or SKU.");
            await _api.CreatePartRmaAsync(RmaPartId.Trim(), 1, RmaReason.Trim());
            Info = "RMA opened — stock adjusted if on hand.";
            RmaPartId = "";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task RunLadderNowAsync()
    {
        try
        {
            await _api.SetLadderAutoAsync(LadderAutoEnabled);
            await _api.RunLadderAutoAsync();
            Info = LadderAutoEnabled ? "Ladder auto on — due SMS steps processed." : "Ladder auto disabled.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task CountTillAsync()
    {
        try
        {
            if (!decimal.TryParse(CountedCash, out var cashDollars))
                throw new InvalidOperationException("Enter counted cash dollars.");
            long? cardCents = null;
            if (!string.IsNullOrWhiteSpace(CountedCard) && decimal.TryParse(CountedCard, out var cardDollars))
                cardCents = (long)Math.Round(cardDollars * 100m);
            var result = await _api.CountCashUpAsync((long)Math.Round(cashDollars * 100m), cardCents, CashNote.Trim());
            CashResult = $"{result.VarianceLabel} · expected cash {Money.Aud(result.ExpectedCashCents)} · counted {Money.Aud(result.CountedCashCents)}";
            Info = "Till count saved.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task AddLostFoundNoteAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(LostFoundNote)) throw new InvalidOperationException("Enter a lost & found note.");
            await _api.AddLostFoundNoteAsync(LostFoundNote.Trim());
            LostFoundNote = "";
            Info = "Lost & found note saved.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ImportCsvAsync()
    {
        try
        {
            await _api.ImportPartsCsvAsync(CsvText);
            Info = "Price book imported.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task FailoverExportAsync()
    {
        try
        {
            await _api.ExportFailoverAsync();
            Info = "Failover dump written on the server (copy that file to a USB stick for a second PC).";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [ObservableProperty] private string exportFrom = DateTime.Now.ToString("yyyy-MM-dd");
    [ObservableProperty] private string exportTo = DateTime.Now.ToString("yyyy-MM-dd");
    [ObservableProperty] private string accountingCsv = "";

    [RelayCommand]
    private async Task AccountingExportAsync()
    {
        try
        {
            var result = await _api.GetAccountingExportAsync(ExportFrom.Trim(), ExportTo.Trim());
            AccountingCsv = result.Csv;
            Info = $"Accounting CSV ready · {result.Rows} payment row(s) · {result.From} to {result.To}.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}

public partial class PartsEtaViewModel : ObservableObject
{
    private readonly ApiClient _api;
    public PartsEtaViewModel(ApiClient api) => _api = api;
    public ObservableCollection<PartsEtaOrderDto> Orders { get; } = new();
    public ObservableCollection<PartsEtaJobDto> JobEtas { get; } = new();
    public ObservableCollection<PartsDigestOrderDto> DueToday { get; } = new();
    public ObservableCollection<SupplierBoardOrderDto> PoBoard { get; } = new();
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;
    [ObservableProperty] private string digestHeader = "";
    [ObservableProperty] private string poHeader = "";
    [ObservableProperty] private string searchQuery = "";
    private List<PartsEtaOrderDto> _allOrders = new();
    private List<PartsEtaJobDto> _allJobEtas = new();
    private List<SupplierBoardOrderDto> _allPoBoard = new();

    [RelayCommand]
    private async Task LoadAsync()
    {
        Error = null;
        try
        {
            var board = await _api.GetPartsEtaBoardAsync();
            _allOrders = board.Orders.ToList();
            _allJobEtas = board.JobEtas.ToList();
            ApplySearchFilter();
            var overdue = _allOrders.Count(o => o.Overdue) + _allJobEtas.Count(j => j.Overdue);
            Info = overdue > 0
                ? $"{_allOrders.Count} open order(s) · {_allJobEtas.Count} ticket ETA(s) · {overdue} overdue"
                : $"{_allOrders.Count} open order(s) · {_allJobEtas.Count} ticket ETA(s)";
            try
            {
                var digest = await _api.GetPartsDigestAsync();
                DueToday.Clear();
                foreach (var row in digest.Orders) DueToday.Add(row);
                DigestHeader = digest.Count == 0
                    ? "Nothing expected today"
                    : $"{digest.Count} order(s) due today or overdue — print PO from the supplier order on the ticket";
            }
            catch { DigestHeader = ""; }
            try
            {
                var pos = await _api.GetSupplierBoardAsync();
                _allPoBoard = pos.Orders.ToList();
                ApplySearchFilter();
                PoHeader = _allPoBoard.Count == 0
                    ? "No open supplier POs"
                    : $"{_allPoBoard.Count} open PO(s) — receive remaining qty to put stock away";
            }
            catch { PoHeader = ""; _allPoBoard.Clear(); PoBoard.Clear(); }
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    partial void OnSearchQueryChanged(string value) => ApplySearchFilter();

    private void ApplySearchFilter()
    {
        var q = (SearchQuery ?? "").Trim();
        Orders.Clear();
        JobEtas.Clear();
        PoBoard.Clear();
        foreach (var row in FilterEtaRows(_allOrders, q, o => o.DisplayLine, o => o.Supplier, o => o.PartName, o => o.Sku))
            Orders.Add(row);
        foreach (var row in FilterEtaRows(_allJobEtas, q, j => j.DisplayLine, j => j.CustomerName))
            JobEtas.Add(row);
        foreach (var row in FilterEtaRows(_allPoBoard, q, p => p.DisplayLine, p => p.Supplier, p => p.PartName, p => p.Sku))
            PoBoard.Add(row);
        if (!string.IsNullOrEmpty(q))
            PoHeader = PoBoard.Count == 0 ? $"No POs match \"{q}\"" : $"{PoBoard.Count} matching open PO(s)";
    }

    private static IEnumerable<T> FilterEtaRows<T>(IEnumerable<T> rows, string q, params Func<T, string>[] fields)
    {
        if (string.IsNullOrWhiteSpace(q)) return rows;
        var needle = q.ToLowerInvariant();
        return rows.Where(row => fields.Any(f => (f(row) ?? "").ToLowerInvariant().Contains(needle, StringComparison.Ordinal)));
    }

    [RelayCommand]
    private async Task ReceivePoAsync(SupplierBoardOrderDto? order)
    {
        try
        {
            if (order is null) throw new InvalidOperationException("Pick a PO.");
            var qty = Math.Max(1, order.Remaining > 0 ? order.Remaining : order.Qty - order.QtyReceived);
            await _api.ReceiveSupplierOrderAsync(order.Id, qty);
            Info = $"Received {qty} · {order.PartName}.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task BatchLabelsAsync(SupplierBoardOrderDto? order)
    {
        try
        {
            if (order is null) throw new InvalidOperationException("Pick a PO.");
            await _api.BatchPoLabelsAsync(order.Id);
            Info = $"Part barcode labels queued for {order.PartName} / {order.Sku}.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}


public partial class SuppliersViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private List<SupplierEntryDto> _allSuppliers = new();
    private List<SupplierBoardOrderDto> _allOpenPos = new();

    public SuppliersViewModel(ApiClient api) => _api = api;

    public ObservableCollection<SupplierEntryDto> Suppliers { get; } = new();
    public ObservableCollection<SupplierBoardOrderDto> OpenPurchaseOrders { get; } = new();

    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;
    [ObservableProperty] private string searchQuery = "";
    [ObservableProperty] private string poSummary = "";
    [ObservableProperty] private string newSupplierName = "";
    [ObservableProperty] private string newSupplierPhone = "";
    [ObservableProperty] private string newSupplierEmail = "";
    [ObservableProperty] private string newSupplierNotes = "";

    [RelayCommand]
    private async Task LoadAsync()
    {
        Error = null;
        try
        {
            var list = await _api.GetSuppliersAsync();
            _allSuppliers = list.Suppliers.ToList();
            ApplySupplierFilter();
            try
            {
                var board = await _api.GetSupplierBoardAsync();
                _allOpenPos = board.Orders.ToList();
                ApplySupplierFilter();
                PoSummary = _allOpenPos.Count == 0
                    ? "No outstanding purchase orders."
                    : $"{_allOpenPos.Count} open PO(s) awaiting receipt — use Receive below or open Parts ETA for the full board.";
            }
            catch
            {
                _allOpenPos.Clear();
                OpenPurchaseOrders.Clear();
                PoSummary = "Open PO summary unavailable.";
            }
            Info = $"{_allSuppliers.Count} supplier(s) on file.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    partial void OnSearchQueryChanged(string value) => ApplySupplierFilter();

    private void ApplySupplierFilter()
    {
        var q = (SearchQuery ?? "").Trim().ToLowerInvariant();
        Suppliers.Clear();
        foreach (var row in _allSuppliers.Where(s =>
                     string.IsNullOrEmpty(q) ||
                     s.Name.ToLowerInvariant().Contains(q) ||
                     (s.Phone ?? "").ToLowerInvariant().Contains(q) ||
                     (s.Email ?? "").ToLowerInvariant().Contains(q)))
            Suppliers.Add(row);

        OpenPurchaseOrders.Clear();
        foreach (var po in _allOpenPos.Where(p =>
                     string.IsNullOrEmpty(q) ||
                     p.DisplayLine.ToLowerInvariant().Contains(q) ||
                     p.Supplier.ToLowerInvariant().Contains(q)))
            OpenPurchaseOrders.Add(po);
    }

    [RelayCommand]
    private async Task SaveSupplierAsync()
    {
        Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(NewSupplierName))
                throw new InvalidOperationException("Enter a supplier name.");
            await _api.SaveSupplierAsync(new
            {
                name = NewSupplierName.Trim(),
                phone = string.IsNullOrWhiteSpace(NewSupplierPhone) ? null : NewSupplierPhone.Trim(),
                email = string.IsNullOrWhiteSpace(NewSupplierEmail) ? null : NewSupplierEmail.Trim(),
                notes = string.IsNullOrWhiteSpace(NewSupplierNotes) ? null : NewSupplierNotes.Trim(),
            });
            Info = $"Saved supplier {NewSupplierName.Trim()}.";
            NewSupplierName = NewSupplierPhone = NewSupplierEmail = NewSupplierNotes = "";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ReceivePoAsync(SupplierBoardOrderDto? order)
    {
        try
        {
            if (order is null) throw new InvalidOperationException("Pick a PO.");
            var qty = Math.Max(1, order.Remaining > 0 ? order.Remaining : order.Qty - order.QtyReceived);
            await _api.ReceiveSupplierOrderAsync(order.Id, qty);
            Info = $"Received {qty} × {order.PartName}.";
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}


public partial class RefurbViewModel : ObservableObject
{
    private readonly ApiClient _api;
    public RefurbViewModel(ApiClient api) => _api = api;

    public ObservableCollection<RefurbUnitDto> Units { get; } = new();
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;
    [ObservableProperty] private string dashboardLine = "";
    [ObservableProperty] private string ownerSetupNotes = "";
    [ObservableProperty] private string filterStatus = "";
    [ObservableProperty] private string newBrand = "Apple";
    [ObservableProperty] private string newModel = "";
    [ObservableProperty] private string newStorage = "128GB";
    [ObservableProperty] private string newColour = "";
    [ObservableProperty] private string newCondition = "Used";
    [ObservableProperty] private string newImei = "";
    [ObservableProperty] private string newPurchase = "0";
    [ObservableProperty] private string newSource = "";
    [ObservableProperty] private string newSellerName = "";
    [ObservableProperty] private string newSellerPhone = "";
    [ObservableProperty] private string selectedUnitId = "";
    [ObservableProperty] private string selectedDetail = "Select a unit.";
    [ObservableProperty] private string ownershipEvidence = "";
    [ObservableProperty] private string imeiCheckResult = "";
    [ObservableProperty] private string accountLockStatus = "clear";
    [ObservableProperty] private string listPrice = "";
    [ObservableProperty] private string packagingInsert = "standard";
    [ObservableProperty] private string partDescription = "";
    [ObservableProperty] private string partCost = "0";
    [ObservableProperty] private string partId = "";
    [ObservableProperty] private string returnReason = "";
    [ObservableProperty] private string qcKey = "display_touch";
    [ObservableProperty] private string qcResult = "pass";
    [ObservableProperty] private string qcReason = "";
    [ObservableProperty] private string ageingLine = "";
    [ObservableProperty] private string dropPrice = "";
    [ObservableProperty] private string dropReason = "Ageing stock";
    public ObservableCollection<string> FloorReadyLines { get; } = new();

    [RelayCommand]
    private async Task LoadAsync()
    {
        Error = null;
        try
        {
            var list = await _api.GetRefurbishedAsync(string.IsNullOrWhiteSpace(FilterStatus) ? null : FilterStatus.Trim());
            Units.Clear();
            foreach (var u in list.Units) Units.Add(u);
            Info = Units.Count == 0 ? "No refurbished stock yet." : $"{Units.Count} unit(s).";
            try
            {
                var dash = await _api.GetRefurbDashboardAsync();
                DashboardLine = dash.SummaryLine;
                OwnerSetupNotes = dash.OwnerSetupNotes ?? "";
            }
            catch
            {
                DashboardLine = "Dashboard requires owner reports permission.";
            }
            try
            {
                var ageing = await _api.GetRefurbAgeingAsync();
                AgeingLine = ageing.SummaryLine;
                FloorReadyLines.Clear();
                foreach (var u in ageing.FloorReadyToday.Take(20))
                    FloorReadyLines.Add(u.TitleLine);
            }
            catch { AgeingLine = ""; FloorReadyLines.Clear(); }
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task DropPriceAsync()
    {
        Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedUnitId)) throw new InvalidOperationException("Select a unit.");
            if (!decimal.TryParse(DropPrice, out var dollars)) throw new InvalidOperationException("Enter the new list price.");
            await _api.DropRefurbPriceAsync(SelectedUnitId, (long)Math.Round(dollars * 100m), DropReason.Trim());
            Info = "List price dropped.";
            await SelectUnitAsync(SelectedUnitId);
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task AcquireAsync()
    {
        Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(NewModel)) throw new InvalidOperationException("Enter the model.");
            if (!decimal.TryParse(NewPurchase, out var dollars)) throw new InvalidOperationException("Enter purchase cost in dollars.");
            var created = await _api.CreateRefurbishedAsync(new
            {
                brand = NewBrand.Trim(),
                model = NewModel.Trim(),
                storage = NewStorage.Trim(),
                colour = NewColour.Trim(),
                condition = NewCondition.Trim(),
                purchaseCents = (long)Math.Round(dollars * 100m),
                imei = string.IsNullOrWhiteSpace(NewImei) ? null : NewImei.Trim(),
                acquisitionSource = string.IsNullOrWhiteSpace(NewSource) ? null : NewSource.Trim(),
                sellerName = string.IsNullOrWhiteSpace(NewSellerName) ? null : NewSellerName.Trim(),
                sellerPhone = string.IsNullOrWhiteSpace(NewSellerPhone) ? null : NewSellerPhone.Trim(),
            });
            Info = "Acquired into refurb stock.";
            SelectedUnitId = created.ToString() ?? "";
            // Prefer parsing id from JSON object
            try
            {
                var json = System.Text.Json.JsonSerializer.Serialize(created);
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("id", out var idEl))
                    SelectedUnitId = idEl.GetString() ?? SelectedUnitId;
            }
            catch { /* ignore */ }
            await LoadAsync();
            if (!string.IsNullOrWhiteSpace(SelectedUnitId))
                await SelectUnitAsync(SelectedUnitId);
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public async Task SelectUnitAsync(string unitId)
    {
        SelectedUnitId = unitId;
        try
        {
            var detail = await _api.GetRefurbishedUnitAsync(unitId);
            var json = System.Text.Json.JsonSerializer.Serialize(detail);
            SelectedDetail = json.Length > 1800 ? json[..1800] + "…" : json;
        }
        catch (Exception ex)
        {
            SelectedDetail = ex.Message;
            Error = ex.Message;
        }
    }

    [RelayCommand]
    private async Task SaveChecksAsync()
    {
        Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedUnitId)) throw new InvalidOperationException("Select a unit.");
            await _api.PatchRefurbishedAsync(SelectedUnitId, new
            {
                ownershipEvidence = OwnershipEvidence.Trim(),
                imeiCheckResult = ImeiCheckResult.Trim(),
                accountLockStatus = AccountLockStatus.Trim(),
                wipeVerified = true,
                packagingInsert = PackagingInsert.Trim(),
                listCents = decimal.TryParse(ListPrice, out var list) ? (long?)Math.Round(list * 100m) : null,
                status = "checks_hold",
                statusNote = "Checks recorded",
            });
            Info = "Checks / hold updated.";
            await SelectUnitAsync(SelectedUnitId);
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveQcAsync()
    {
        Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedUnitId)) throw new InvalidOperationException("Select a unit.");
            await _api.PatchRefurbishedAsync(SelectedUnitId, new
            {
                qc = new { key = QcKey.Trim(), result = QcResult.Trim(), reason = string.IsNullOrWhiteSpace(QcReason) ? null : QcReason.Trim() },
                status = "quality_check",
                statusNote = "QC update",
            });
            Info = "QC item saved.";
            await SelectUnitAsync(SelectedUnitId);
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ConsumePartAsync()
    {
        Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedUnitId)) throw new InvalidOperationException("Select a unit.");
            if (string.IsNullOrWhiteSpace(PartDescription)) throw new InvalidOperationException("Describe the part used.");
            if (!decimal.TryParse(PartCost, out var dollars)) throw new InvalidOperationException("Enter part cost.");
            await _api.PatchRefurbishedAsync(SelectedUnitId, new
            {
                part = new
                {
                    description = PartDescription.Trim(),
                    costCents = (long)Math.Round(dollars * 100m),
                    partId = string.IsNullOrWhiteSpace(PartId) ? null : PartId.Trim(),
                    consume = !string.IsNullOrWhiteSpace(PartId),
                },
                status = "repairing",
                statusNote = "Part consumed",
            });
            Info = "Part recorded on refurb unit.";
            await SelectUnitAsync(SelectedUnitId);
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ListForSaleAsync()
    {
        Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedUnitId)) throw new InvalidOperationException("Select a unit.");
            await _api.ListRefurbishedForSaleAsync(SelectedUnitId);
            Info = "Ready for sale — POS barcode linked. Scan the unit barcode on POS.";
            await SelectUnitAsync(SelectedUnitId);
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task PrintCardAsync()
    {
        Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedUnitId)) throw new InvalidOperationException("Select a unit.");
            await _api.EnqueueDeviceCardAsync(SelectedUnitId);
            Info = "Device card queued for A4 print.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ProcessReturnAsync()
    {
        Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedUnitId)) throw new InvalidOperationException("Select a unit.");
            if (string.IsNullOrWhiteSpace(ReturnReason)) throw new InvalidOperationException("Enter the return reason.");
            await _api.ReturnRefurbishedAsync(SelectedUnitId, ReturnReason.Trim());
            Info = "Return logged — unit in review queue (not Ready for Sale).";
            await SelectUnitAsync(SelectedUnitId);
            await LoadAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [ObservableProperty] private string marketplaceDraft = "";

    [RelayCommand]
    private async Task MarketplaceFacebookAsync() => await BuildMarketplaceAsync("facebook");

    [RelayCommand]
    private async Task MarketplaceEbayAsync() => await BuildMarketplaceAsync("ebay");

    private async Task BuildMarketplaceAsync(string channel)
    {
        Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedUnitId)) throw new InvalidOperationException("Select a unit.");
            var draft = await _api.MarketplaceDraftAsync(SelectedUnitId, channel);
            MarketplaceDraft = draft.Body;
            Info = $"{channel} draft ready — copy from the box below.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task GenerateListingAsync()
    {
        Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedUnitId)) throw new InvalidOperationException("Select a unit.");
            await _api.PatchRefurbishedAsync(SelectedUnitId, new { generateListing = true });
            Info = "Listing text generated (editable on the unit record).";
            await SelectUnitAsync(SelectedUnitId);
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}

public partial class HelpViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly AuthSession _session;
    private readonly IKeyboardShortcutsService _shortcuts;

    public HelpViewModel(ApiClient api, AuthSession session, IAppSettingsStore settings, IKeyboardShortcutsService shortcuts)
    {
        _api = api;
        _session = session;
        _shortcuts = shortcuts;
        ClientVersionLabel = ClientBrand.VersionLabel;
        ServerUrl = settings.ServerUrl ?? ClientBrand.DefaultServerUrl;
        ReleaseNotesPath = ClientBrand.ReleaseNotesRelativePath;
        UpdateSigningNote =
            "Verified installers and Authenticode checks are handled by Windows and your deployment channel — not inside Workshop OS.";
    }

    [ObservableProperty] private string clientVersionLabel = "";
    [ObservableProperty] private string serverUrl = "";
    [ObservableProperty] private string updateStatusLine = "Check Settings → Application updates or refresh below.";
    [ObservableProperty] private string serverVersionLine = "";
    [ObservableProperty] private string releaseNotesPath = "";
    [ObservableProperty] private string updateSigningNote = "";
    [ObservableProperty] private string clientUpdateUrl = "";
    [ObservableProperty] private string overallStatus = "…";
    [ObservableProperty] private string databaseStatus = "";
    [ObservableProperty] private string versionLine = "";
    [ObservableProperty] private string backupLine = "";
    [ObservableProperty] private string squareLine = "";
    [ObservableProperty] private string smsLine = "";
    [ObservableProperty] private string emailLine = "";
    [ObservableProperty] private string websiteLine = "";
    [ObservableProperty] private string offlineQueueLine = "";
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;
    [ObservableProperty] private bool canExport;
    [ObservableProperty] private string shortcutFilter = "";

    public ObservableCollection<ShortcutGuideRow> ShortcutRows { get; } = new();

    public Visibility ExportVisibility => CanExport ? Visibility.Visible : Visibility.Collapsed;
    public Visibility UpdateDownloadVisibility =>
        string.IsNullOrWhiteSpace(ClientUpdateUrl) ? Visibility.Collapsed : Visibility.Visible;

    partial void OnCanExportChanged(bool value) => OnPropertyChanged(nameof(ExportVisibility));
    partial void OnClientUpdateUrlChanged(string value) => OnPropertyChanged(nameof(UpdateDownloadVisibility));

    partial void OnShortcutFilterChanged(string value) => RefreshShortcutRows();

    private void RefreshShortcutRows()
    {
        ShortcutRows.Clear();
        foreach (var row in _shortcuts.GuideRows(ShortcutFilter))
            ShortcutRows.Add(row);
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        Error = null;
        var role = _session.User?.Role ?? "";
        CanExport = role is "owner" or "admin";
        RefreshShortcutRows();
        try
        {
            if (!_api.IsOnline)
            {
                OverallStatus = "Offline";
                DatabaseStatus = "Cannot reach server";
                OfflineQueueLine = $"{_api.PendingOffline} change(s) queued on this PC.";
                ServerVersionLine = "Server unavailable while offline.";
                return;
            }
            var health = await _api.GetHealthDetailAsync();
            OverallStatus = health.OverallStatus;
            DatabaseStatus = health.Database.Ok
                ? $"Connected ({health.Database.LatencyMs ?? 0} ms)"
                : "Database unreachable";
            VersionLine = $"{health.Version.Product} {health.Version.VersionLabel} · server {health.Version.ServerPackage}";
            ServerVersionLine = $"Health API · v{health.Version.Version} ({health.Version.ServerPackage})";
            await LoadUpdateStatusAsync();
            BackupLine = health.BackupStale
                ? "No recent backup — run one from Settings or Owner hub"
                : $"Last backup {health.LastBackupAgeHours ?? 0}h ago · schedule {(health.BackupScheduleEnabled ? "on" : "off")}";
            SquareLine = health.Integrations.Square.Summary;
            SmsLine = health.Integrations.Sms.Summary;
            EmailLine = health.Integrations.Email.Summary;
            WebsiteLine = health.Integrations.Website.Summary;
            OfflineQueueLine = _api.PendingOffline > 0
                ? $"{_api.PendingOffline} offline change(s) on this PC."
                : health.PendingOfflineNote;
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    private async Task LoadUpdateStatusAsync()
    {
        try
        {
            var update = await _api.GetClientUpdateAsync(ClientBrand.Version);
            ClientUpdateUrl = update.DownloadUrl;
            ServerVersionLine = $"Client-update API · server {update.ServerVersion}";
            UpdateStatusLine = update.Required
                ? $"Update required — minimum {update.MinClientVersion}. {update.Notes}"
                : update.UpdateAvailable
                    ? $"Update available. {update.Notes}"
                    : $"This client matches server release {update.ServerLabel}.";
        }
        catch
        {
            UpdateStatusLine = "Client-update API unavailable (older server). See health version above.";
        }
    }

    [RelayCommand]
    private async Task OpenUpdateDownloadAsync()
    {
        if (string.IsNullOrWhiteSpace(ClientUpdateUrl)) return;
        try
        {
            await Launcher.LaunchUriAsync(new Uri(ClientUpdateUrl));
            Info = "Opening update download…";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task OpenReleaseNotesAsync()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, ClientBrand.ReleaseNotesRelativePath),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ClientBrand.ReleaseNotesRelativePath)),
        };
        foreach (var path in candidates)
        {
            if (!File.Exists(path)) continue;
            try
            {
                await Launcher.LaunchUriAsync(new Uri(path));
                Info = "Opened release notes.";
                return;
            }
            catch { /* fall through */ }
        }

        var package = new DataPackage();
        package.SetText(ClientBrand.ReleaseNotesRelativePath);
        Clipboard.SetContent(package);
        Info = $"Release notes path copied ({ClientBrand.ReleaseNotesRelativePath}).";
    }

    [RelayCommand]
    private async Task ExportDiagnosticsAsync()
    {
        Error = null;
        try
        {
            var payload = await _api.ExportHealthDiagnosticsAsync();
            var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
            var package = new DataPackage();
            package.SetText(json);
            Clipboard.SetContent(package);
            Info = $"Diagnostics copied ({payload.ExportedAt}). No secrets included.";
        }
        catch (Exception ex) { Error = ex.Message; }
    }
}
