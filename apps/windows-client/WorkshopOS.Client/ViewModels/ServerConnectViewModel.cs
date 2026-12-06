using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Streams;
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

