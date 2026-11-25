using System.Collections.ObjectModel;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using WorkshopOS.Client.Services;
using WorkshopOS.Contracts.Common;
using WorkshopOS.Contracts.Operations;

namespace WorkshopOS.Client.ViewModels;

public partial class ServerConnectViewModel : ObservableObject
{
    private readonly IAppSettingsStore _settings;
    private readonly ApiClient _api;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    [ObservableProperty] private string _serverUrl = "http://127.0.0.1:5088";
    [ObservableProperty] private string _pairingCode = string.Empty;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _statusText;
    public ObservableCollection<string> FoundServers { get; } = new();

    public ServerConnectViewModel(IAppSettingsStore settings, ApiClient api)
    {
        _settings = settings;
        _api = api;
        if (!string.IsNullOrWhiteSpace(settings.ServerUrl))
            ServerUrl = settings.ServerUrl;
    }

    public Action<string>? Navigate { get; set; }
    public Action? FoundServersChanged { get; set; }

    /// <summary>Background LAN scan used when the connect page opens.</summary>
    public async Task QuietScanAsync()
    {
        try
        {
            StatusText = "Looking for shop servers on this Wi‑Fi…";
            FoundServers.Clear();
            var found = await ScanLanAsync(null, TimeSpan.FromSeconds(5));
            foreach (var url in found)
                FoundServers.Add(url);
            FoundServersChanged?.Invoke();

            if (found.Count == 1)
            {
                ServerUrl = found[0];
                StatusText = $"Found one server: {found[0]} — tap Connect or use the button above.";
            }
            else if (found.Count > 1)
            {
                StatusText = $"Found {found.Count} servers — pick one from the list, or enter a pairing code.";
            }
            else
            {
                StatusText = "No server auto-found yet. Enter a pairing code, paste a URL, or tap Find.";
            }
        }
        catch
        {
            StatusText = null;
        }
    }

    [RelayCommand]
    private async Task ConnectAsync()
    {
        Error = null;
        IsBusy = true;
        try
        {
            ApplySmartPaste();

            if (!string.IsNullOrWhiteSpace(PairingCode) && LooksLikePairingCode(PairingCode) &&
                (string.IsNullOrWhiteSpace(ServerUrl) || ServerUrl.Contains("127.0.0.1")))
            {
                await ConnectWithCodeCoreAsync();
                return;
            }

            if (!string.IsNullOrWhiteSpace(PairingCode) && LooksLikePairingCode(PairingCode))
            {
                var code = NormalizeCode(PairingCode);
                var match = await FindByPairingCodeAsync(code);
                if (match is not null)
                    ServerUrl = match;
                else if (!string.IsNullOrWhiteSpace(ServerUrl))
                {
                    // URL was typed/pasted — still verify the code matches that host.
                    var d = await TryDiscoveryAsync(ServerUrl.Trim().TrimEnd('/'));
                    if (d is null)
                        throw new InvalidOperationException("Could not reach that server URL.");
                    if (!string.Equals(NormalizeCode(d.PairingCode), code, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException(
                            $"Pairing code {code} does not match the server at {ServerUrl} (server has {d.PairingCode}).");
                }
            }

            await ConnectToUrlAsync(ServerUrl);
        }
        catch (Exception ex)
        {
            Error = $"Unable to connect to {ClientBrand.AppName} Server. {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task ConnectWithCodeAsync()
    {
        Error = null;
        IsBusy = true;
        try
        {
            ApplySmartPaste();
            if (!string.IsNullOrWhiteSpace(ServerUrl) &&
                (string.IsNullOrWhiteSpace(PairingCode) || !LooksLikePairingCode(PairingCode)))
            {
                await ConnectToUrlAsync(ServerUrl);
                return;
            }

            await ConnectWithCodeCoreAsync();
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task FindOnNetworkAsync()
    {
        Error = null;
        IsBusy = true;
        StatusText = $"Scanning this network for {ClientBrand.AppName}…";
        FoundServers.Clear();
        FoundServersChanged?.Invoke();
        try
        {
            var found = await ScanLanAsync(null, TimeSpan.FromSeconds(8));
            foreach (var url in found)
                FoundServers.Add(url);
            FoundServersChanged?.Invoke();

            if (found.Count == 0)
            {
                Error = $"No {ClientBrand.AppName} servers found on this LAN. Open http://<server-ip>:5088/connect on a browser, or enter the URL / pairing code.";
                StatusText = null;
                return;
            }

            if (!string.IsNullOrWhiteSpace(PairingCode) && LooksLikePairingCode(PairingCode))
            {
                var code = NormalizeCode(PairingCode);
                var match = await FindByPairingCodeAsync(code, found);
                if (match is not null)
                {
                    ServerUrl = match;
                    StatusText = $"Matched pairing code on {match}";
                    await ConnectToUrlAsync(match);
                    return;
                }
            }

            ServerUrl = found[0];
            if (found.Count == 1)
            {
                StatusText = $"Found {found[0]} — connecting…";
                await ConnectToUrlAsync(found[0]);
                return;
            }

            StatusText = $"Found {found.Count} servers — selected {found[0]}. Pick another URL if needed, then Connect.";
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
        finally { IsBusy = false; }
    }

    private async Task ConnectWithCodeCoreAsync()
    {
        ApplySmartPaste();
        var code = NormalizeCode(PairingCode);
        if (string.IsNullOrWhiteSpace(code) || !LooksLikePairingCode(code))
            throw new InvalidOperationException("Enter the pairing code from http://<server>:5088/connect (e.g. WOS-AB12), or paste the server URL.");

        StatusText = $"Looking for {code} on this network…";
        var match = await FindByPairingCodeAsync(code);
        if (match is null)
            throw new InvalidOperationException($"No server with code {code} on this LAN. Same Wi‑Fi? Or paste the server URL.");

        ServerUrl = match;
        await ConnectToUrlAsync(match);
    }

    /// <summary>
    /// Accepts pasted connect-page text: bare URL, "WOS-XXXX", or "WOS-XXXX http://host:5088".
    /// </summary>
    private void ApplySmartPaste()
    {
        var raw = (PairingCode ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(raw)) return;

        // URL pasted into the pairing box
        if (raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            var uri = raw.Split(' ', '\t', '\r', '\n')[0].TrimEnd('/');
            // Strip /connect path if user copied the browser address bar
            if (uri.EndsWith("/connect", StringComparison.OrdinalIgnoreCase))
                uri = uri[..^"/connect".Length].TrimEnd('/');
            ServerUrl = uri;
            PairingCode = string.Empty;
            return;
        }

        // "WOS-XXXX http://..." or "code|url"
        var parts = raw.Replace('|', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length >= 2)
        {
            var codePart = parts.FirstOrDefault(LooksLikePairingCode);
            var urlPart = parts.FirstOrDefault(p =>
                p.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                p.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
            if (codePart is not null)
                PairingCode = NormalizeCode(codePart);
            if (urlPart is not null)
            {
                var uri = urlPart.TrimEnd('/');
                if (uri.EndsWith("/connect", StringComparison.OrdinalIgnoreCase))
                    uri = uri[..^"/connect".Length].TrimEnd('/');
                ServerUrl = uri;
            }
        }
        else if (LooksLikePairingCode(raw))
        {
            PairingCode = NormalizeCode(raw);
        }
    }

    private static bool LooksLikePairingCode(string? value)
    {
        var c = NormalizeCode(value);
        return c.Length is >= 4 and <= 12 && c.Contains('-');
    }

    private async Task ConnectToUrlAsync(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new InvalidOperationException("Server URL is empty.");

        _settings.ServerUrl = url.Trim().TrimEnd('/');
        ServerUrl = _settings.ServerUrl;
        var health = await _api.HealthAsync();
        if (!health.Database)
            throw new InvalidOperationException("API reachable but database is offline.");

        StatusText = $"Connected · API {health.ApiVersion}";
        var setup = await _api.SetupStatusAsync();
        Navigate?.Invoke(setup.IsComplete ? "login" : "setup");
    }

    private async Task<string?> FindByPairingCodeAsync(string code, IReadOnlyList<string>? candidates = null)
    {
        var urls = candidates ?? await ScanLanAsync(code, TimeSpan.FromSeconds(10));
        foreach (var url in urls)
        {
            var d = await TryDiscoveryAsync(url);
            if (d is not null && string.Equals(NormalizeCode(d.PairingCode), code, StringComparison.OrdinalIgnoreCase))
                return url;
        }
        return null;
    }

    private static async Task<IReadOnlyList<string>> ScanLanAsync(string? requiredCode, TimeSpan budget)
    {
        using var cts = new CancellationTokenSource(budget);
        var targets = BuildProbeUrls();
        var bag = new System.Collections.Concurrent.ConcurrentBag<string>();

        try
        {
            await Parallel.ForEachAsync(targets, new ParallelOptions
            {
                MaxDegreeOfParallelism = 48,
                CancellationToken = cts.Token
            }, async (url, token) =>
            {
                var d = await TryDiscoveryAsync(url, token);
                if (d is null) return;
                if (requiredCode is not null &&
                    !string.Equals(NormalizeCode(d.PairingCode), NormalizeCode(requiredCode), StringComparison.OrdinalIgnoreCase))
                    return;
                bag.Add(url);
            });
        }
        catch (OperationCanceledException)
        {
            /* budget elapsed — return whatever we found */
        }

        return bag.OrderBy(u => u.Contains("127.0.0.1") ? 0 : 1).ThenBy(u => u).ToList();
    }

    private static async Task<DiscoveryDto?> TryDiscoveryAsync(string baseUrl, CancellationToken ct = default)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(450) };
            using var response = await http.GetAsync(baseUrl.TrimEnd('/') + "/api/discovery", ct);
            if (!response.IsSuccessStatusCode) return null;
            return await response.Content.ReadFromJsonAsync<DiscoveryDto>(JsonOptions, ct);
        }
        catch
        {
            return null;
        }
    }

    private static List<string> BuildProbeUrls()
    {
        const int port = 5088;
        var urls = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            $"http://127.0.0.1:{port}",
            $"http://localhost:{port}"
        };

        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback) continue;
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var ip = ua.Address.GetAddressBytes();
                    if (ip[0] == 127) continue;
                    // Probe this host + common gateway + a slice of the /24 (fast enough for a shop LAN)
                    urls.Add($"http://{ua.Address}:{port}");
                    urls.Add($"http://{ip[0]}.{ip[1]}.{ip[2]}.1:{port}");
                    urls.Add($"http://{ip[0]}.{ip[1]}.{ip[2]}.254:{port}");
                    for (var host = 2; host <= 40; host++)
                        urls.Add($"http://{ip[0]}.{ip[1]}.{ip[2]}.{host}:{port}");
                    for (var host = 100; host <= 120; host++)
                        urls.Add($"http://{ip[0]}.{ip[1]}.{ip[2]}.{host}:{port}");
                }
            }
        }
        catch
        {
            /* keep localhost probes */
        }

        return urls.ToList();
    }

    private static string NormalizeCode(string? code) =>
        (code ?? "").Trim().ToUpperInvariant().Replace(" ", "");
}

public partial class SetupViewModel : ObservableObject
{
    private readonly ApiClient _api;

    [ObservableProperty] private string _businessName = string.Empty;
    [ObservableProperty] private string _phone = string.Empty;
    [ObservableProperty] private string _email = string.Empty;
    [ObservableProperty] private string _abn = string.Empty;
    [ObservableProperty] private string _address = string.Empty;
    [ObservableProperty] private string _suburb = string.Empty;
    [ObservableProperty] private string _state = "QLD";
    [ObservableProperty] private string _postcode = string.Empty;
    [ObservableProperty] private string _website = string.Empty;
    [ObservableProperty] private bool _gstRegistered = true;
    [ObservableProperty] private string _ownerName = string.Empty;
    [ObservableProperty] private string _ownerEmail = string.Empty;
    [ObservableProperty] private string _ownerPassword = string.Empty;
    [ObservableProperty] private string _ownerPin = string.Empty;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isHomeWorkshop = true;
    [ObservableProperty] private bool _showBeginnerTips;

    public SetupViewModel(ApiClient api) => _api = api;
    public Action? OnCompleted { get; set; }

    [RelayCommand]
    private async Task CompleteAsync()
    {
        Error = null;
        IsBusy = true;
        try
        {
            var style = IsHomeWorkshop ? WorkshopStyles.Home : WorkshopStyles.FullShop;
            var pin = string.IsNullOrWhiteSpace(OwnerPin) ? null : OwnerPin.Trim();
            await _api.CompleteSetupAsync(new(
                BusinessName, Phone, Email, Abn, Address, Suburb, State, Postcode, Website,
                GstRegistered, 0.10m, "AUD", 110m, OwnerName, OwnerEmail, OwnerPassword, "#0F766E",
                style, ShowBeginnerTips, pin));
            OnCompleted?.Invoke();
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { IsBusy = false; }
    }
}

public partial class LoginViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly IAppSettingsStore _settings;

    [ObservableProperty] private string _email = string.Empty;
    [ObservableProperty] private string _password = string.Empty;
    [ObservableProperty] private string _pin = string.Empty;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _rememberEmail = true;
    [ObservableProperty] private string _hint = "PIN or password.";

    public LoginViewModel(ApiClient api, IAppSettingsStore settings)
    {
        _api = api;
        _settings = settings;
        RememberEmail = settings.RememberEmail;
        if (RememberEmail && !string.IsNullOrWhiteSpace(settings.RememberedEmail))
            Email = settings.RememberedEmail!;
    }

    public Action? OnLoggedIn { get; set; }
    /// <summary>True when email was prefilled so the login page can focus the password box.</summary>
    public bool HasPrefillEmail => !string.IsNullOrWhiteSpace(Email);

    partial void OnRememberEmailChanged(bool value) => _settings.RememberEmail = value;

    public void UsePinMode()
    {
        Error = null;
        Hint = "Enter your PIN.";
    }

    public void UsePasswordMode()
    {
        Error = null;
        Hint = "Enter your password.";
    }

    public void AppendPinDigit(string digit)
    {
        Error = null;
        if (Pin.Length >= 8) return;
        Pin += digit;
    }

    public void ClearPin()
    {
        Pin = string.Empty;
        Error = null;
    }

    [RelayCommand]
    private async Task LoginAsync()
    {
        Error = null;
        IsBusy = true;
        try
        {
            _settings.RememberEmail = RememberEmail;
            await _api.LoginAsync(Email.Trim(), Password);
            OnLoggedIn?.Invoke();
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task LoginWithPinAsync()
    {
        Error = null;
        if (Pin.Length is < 4 or > 8)
        {
            Error = "Enter a 4–8 digit PIN.";
            return;
        }

        IsBusy = true;
        try
        {
            await _api.LoginWithPinAsync(Pin);
            OnLoggedIn?.Invoke();
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            Pin = string.Empty;
        }
        finally { IsBusy = false; }
    }
}

public partial class ShellViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly AuthSession _session;
    private readonly IAppSettingsStore _settings;
    private readonly HashSet<Guid> _knownNotificationIds = new();
    private bool _notificationBaselineSet;
    private CancellationTokenSource? _pollCts;
    private DispatcherQueueTimer? _bannerDismissTimer;

    [ObservableProperty] private string _productName = ClientBrand.AppName;
    [ObservableProperty] private string _brandTitle = ClientBrand.ShopBrand;
    [ObservableProperty] private string _businessName = string.Empty;
    [ObservableProperty] private string _userDisplay = string.Empty;
    [ObservableProperty] private string _userRole = string.Empty;
    [ObservableProperty] private string _currentPageTitle = "Home";
    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private string? _searchStatus;
    [ObservableProperty] private IReadOnlyList<ModuleDto> _modules = Array.Empty<ModuleDto>();
    [ObservableProperty] private bool _isOffline;
    [ObservableProperty] private bool _hasUnread;
    [ObservableProperty] private int _unreadCount;
    [ObservableProperty] private bool _isBannerOpen;
    [ObservableProperty] private string _bannerTitle = string.Empty;
    [ObservableProperty] private string _bannerMessage = string.Empty;
    [ObservableProperty] private string _notificationsEmpty = "No notifications yet.";
    [ObservableProperty] private bool _showNotificationsEmpty = true;
    [ObservableProperty] private bool _isHomeMode;
    [ObservableProperty] private bool _showBeginnerTips = true;

    public ObservableCollection<WorkshopOS.Contracts.Operations.NotificationDto> Notifications { get; } = new();

    /// <summary>Shop sections. The shell shows these as top-level items; pages inside use sub-tabs.</summary>
    public static readonly (string Title, string[] Keys)[] NavGroups =
    [
        ("Jobs", ["dashboard", "repairs", "calendar", "quotes", "warranty_claims"]),
        ("Customers", ["customers"]),
        ("Inventory", ["inventory", "purchasing", "used", "donors", "fitment"]),
        ("POS", ["pos", "invoices", "refunds"]),
        ("Owner", ["reports", "expenses", "website_inbox"])
    ];

    /// <summary>Same sections, fewer sub-tabs, for a one-person shop.</summary>
    public static readonly (string Title, string[] Keys)[] HomeNavGroups =
    [
        ("Jobs", ["dashboard", "repairs", "calendar", "quotes"]),
        ("Customers", ["customers"]),
        ("Parts", ["inventory"]),
        ("Money", ["reports"])
    ];

    public (string Title, string[] Keys)[] ActiveNavGroups =>
        IsHomeMode ? HomeNavGroups : NavGroups;

    /// <summary>Module key → permission required to see the tab (owner bypasses).</summary>
    public static readonly IReadOnlyDictionary<string, string> ModulePermission =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["dashboard"] = "", // always when shop-visible
            ["repairs"] = "tickets.view",
            ["calendar"] = "bookings.view",
            ["customers"] = "customers.view",
            ["quotes"] = "quotes.view",
            ["invoices"] = "invoices.view",
            ["expenses"] = "expenses.view",
            ["pos"] = "pos.view",
            ["inventory"] = "inventory.view",
            ["used"] = "used.view",
            ["donors"] = "used.view",
            ["loans"] = "tickets.view",
            ["warranty_claims"] = "tickets.view",
            ["refunds"] = "payments.view",
            ["website_inbox"] = "selltech.view",
            ["fitment"] = "inventory.view",
            ["reports"] = "reports.view"
        };

    public ObservableCollection<SearchHitRow> SearchHits { get; } = new();
    [ObservableProperty] private bool _isCommandCentreOpen;
    [ObservableProperty] private SearchHitRow? _selectedSearchHit;
    [ObservableProperty] private bool _canOpenSettings;
    [ObservableProperty] private bool _canRestartServer;

    public ShellViewModel(ApiClient api, AuthSession session, IAppSettingsStore settings)
    {
        _api = api;
        _session = session;
        _settings = settings;
        if (session.User is not null)
        {
            UserDisplay = session.User.DisplayName;
            UserRole = string.IsNullOrWhiteSpace(session.User.RoleName)
                ? session.User.RoleKey
                : session.User.RoleName;
            BusinessName = session.User.Business?.Name ?? string.Empty;
            CanOpenSettings = HasPermission("settings.view")
                || HasPermission("settings.manage")
                || HasPermission("staff.view")
                || HasPermission("backups.manage")
                || HasPermission("pricing.view")
                || HasPermission("pos.manage")
                || HasPermission("integrations.manage")
                || HasPermission("expenses.view");
            CanRestartServer = session.User.IsOwner
                || string.Equals(session.User.RoleKey, "owner", StringComparison.OrdinalIgnoreCase)
                || string.Equals(session.User.RoleKey, "administrator", StringComparison.OrdinalIgnoreCase);
        }
    }

    public bool HasPermission(string key)
    {
        var user = _session.User;
        if (user is null) return false;
        if (user.IsOwner) return true;
        if (string.IsNullOrWhiteSpace(key)) return true;
        return user.Permissions.Any(p => string.Equals(p, key, StringComparison.OrdinalIgnoreCase));
    }

    public bool CanSeeModule(string moduleKey)
    {
        if (!ModulePermission.TryGetValue(moduleKey, out var perm))
            return HasPermission("settings.view");
        if (string.IsNullOrEmpty(perm)) return true;
        return HasPermission(perm);
    }

    public Action<string, int, bool>? OpenModule { get; set; }
    public Action? LoggedOut { get; set; }

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            try
            {
                var style = await _api.GetAsync<WorkshopStyleSettingsDto>("api/settings/workshop-style");
                IsHomeMode = WorkshopStyles.IsHome(style.Style);
                ShowBeginnerTips = style.ShowBeginnerTips;
                BrandTitle = IsHomeMode ? "Workshop" : ClientBrand.ShopBrand;
            }
            catch
            {
                // Prefer the simple home nav if the server is old / unreachable.
                IsHomeMode = true;
                ShowBeginnerTips = false;
                BrandTitle = "Workshop";
            }

            Modules = await _api.GetAsync<IReadOnlyList<ModuleDto>>("api/settings/modules");
            IsOffline = false;
        }
        catch
        {
            IsOffline = true;
        }

        await RefreshNotificationsAsync(showBannerForNew: false);
        StartNotificationPolling();
    }

    public void StopNotificationPolling()
    {
        _pollCts?.Cancel();
        _pollCts?.Dispose();
        _pollCts = null;
        _bannerDismissTimer?.Stop();
        _bannerDismissTimer = null;
    }

    private void StartNotificationPolling()
    {
        StopNotificationPolling();
        _pollCts = new CancellationTokenSource();
        var token = _pollCts.Token;
        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(20), token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                try
                {
                    await RefreshNotificationsAsync(showBannerForNew: true);
                }
                catch
                {
                    /* keep polling */
                }
            }
        }, token);
    }

    public async Task RefreshNotificationsAsync(bool showBannerForNew)
    {
        try
        {
            var list = await _api.GetAsync<IReadOnlyList<WorkshopOS.Contracts.Operations.NotificationDto>>("api/notifications");
            var ordered = list.OrderByDescending(n => n.CreatedAt).ToList();

            void ApplyUi()
            {
                Notifications.Clear();
                foreach (var n in ordered.Take(25))
                    Notifications.Add(n);

                ShowNotificationsEmpty = Notifications.Count == 0;
                NotificationsEmpty = "No notifications yet.";
                UnreadCount = ordered.Count(n => !n.IsRead);
                HasUnread = UnreadCount > 0;

                if (!_notificationBaselineSet)
                {
                    foreach (var n in ordered)
                        _knownNotificationIds.Add(n.Id);
                    _notificationBaselineSet = true;
                    return;
                }

                var newcomers = ordered.Where(n => _knownNotificationIds.Add(n.Id)).ToList();
                if (showBannerForNew && newcomers.Count > 0)
                {
                    var latest = newcomers.OrderByDescending(n => n.CreatedAt).First();
                    BannerTitle = newcomers.Count == 1 ? latest.Title : $"{newcomers.Count} new notifications";
                    BannerMessage = newcomers.Count == 1
                        ? (string.IsNullOrWhiteSpace(latest.Body) ? "Tap the bell for details." : latest.Body)
                        : latest.Title;
                    IsBannerOpen = true;
                    ScheduleBannerAutoDismiss();
                }
            }

            var dq = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            if (dq is null && WorkshopOS.Client.App.MainWindowInstance is not null)
                dq = WorkshopOS.Client.App.MainWindowInstance.DispatcherQueue;

            if (dq is not null && !dq.HasThreadAccess)
            {
                var tcs = new TaskCompletionSource();
                dq.TryEnqueue(() =>
                {
                    try { ApplyUi(); tcs.SetResult(); }
                    catch (Exception ex) { tcs.SetException(ex); }
                });
                await tcs.Task;
            }
            else
            {
                ApplyUi();
            }
        }
        catch
        {
            /* offline / auth — leave existing list */
        }
    }

    private void ScheduleBannerAutoDismiss()
    {
        var dq = WorkshopOS.Client.App.MainWindowInstance?.DispatcherQueue;
        if (dq is null) return;

        _bannerDismissTimer?.Stop();
        _bannerDismissTimer = dq.CreateTimer();
        _bannerDismissTimer.Interval = TimeSpan.FromSeconds(6);
        _bannerDismissTimer.IsRepeating = false;
        _bannerDismissTimer.Tick += (_, _) =>
        {
            IsBannerOpen = false;
            _bannerDismissTimer?.Stop();
        };
        _bannerDismissTimer.Start();
    }

    public async Task MarkNotificationReadAsync(Guid id)
    {
        try
        {
            await _api.PostAsync($"api/notifications/{id}/read");
            await RefreshNotificationsAsync(showBannerForNew: false);
        }
        catch
        {
            /* ignore */
        }
    }

    public Action<string>? OpenSearchRoute { get; set; }

    [RelayCommand]
    private void OpenCommandCentre()
    {
        IsCommandCentreOpen = true;
        _ = SearchAsync();
    }

    [RelayCommand]
    private void CloseCommandCentre() => IsCommandCentreOpen = false;

    [RelayCommand]
    private async Task SearchAsync()
    {
        try
        {
            var q = SearchQuery?.Trim() ?? "";
            if (q.Length >= 2)
            {
                try
                {
                    var label = await _api.GetAsync<RepairLookupDto>($"api/counter/lookup?code={Uri.EscapeDataString(q)}");
                    IsCommandCentreOpen = false;
                    SearchStatus = $"Opened {label.TicketNumber}";
                    OpenSearchRoute?.Invoke($"/repairs/{label.Id}");
                    return;
                }
                catch
                {
                    /* Not a job label. Fall through to the normal search. */
                }
            }
            var result = await _api.GetAsync<SearchResponse>($"api/search?q={Uri.EscapeDataString(q)}");
            SearchHits.Clear();
            foreach (var g in result.Groups)
            {
                foreach (var h in g.Hits)
                    SearchHits.Add(new SearchHitRow(g.Type, h.Id, h.Title, h.Subtitle, h.Route));
            }
            var total = SearchHits.Count;
            SearchStatus = total == 0
                ? (string.IsNullOrWhiteSpace(q) ? "Search or type a command…" : $"No results for “{result.Query}”.")
                : $"{total} · Enter open · Esc close";
            IsCommandCentreOpen = true;
        }
        catch (Exception ex)
        {
            SearchStatus = ex.Message;
        }
    }

    [RelayCommand]
    private void ActivateSearchHit(SearchHitRow? hit)
    {
        hit ??= SelectedSearchHit;
        if (hit is null) return;
        IsCommandCentreOpen = false;
        SearchStatus = null;
        OpenSearchRoute?.Invoke(hit.Route);
    }

    public void NavigateByKey(string key)
    {
        var module = Modules.FirstOrDefault(m => m.Key == key);
        if (module is not null)
        {
            CurrentPageTitle = module.Title;
            OpenModule?.Invoke(module.Key, module.Phase, module.Implemented);
            return;
        }

        // Offline / modules not loaded — still open known implemented destinations.
        CurrentPageTitle = key;
        OpenModule?.Invoke(key, 1, true);
    }

    [RelayCommand]
    private void NavigateModule(ModuleDto? module)
    {
        if (module is null) return;
        CurrentPageTitle = module.Title;
        OpenModule?.Invoke(module.Key, module.Phase, module.Implemented);
    }

    [RelayCommand]
    private async Task LogoutAsync()
    {
        StopNotificationPolling();
        await _api.LogoutAsync();
        LoggedOut?.Invoke();
    }
}

public sealed class SearchHitRow
{
    public SearchHitRow(string group, string id, string title, string? subtitle, string route)
    {
        Group = group;
        Id = id;
        Title = title;
        Subtitle = subtitle;
        Route = route;
        Display = string.IsNullOrWhiteSpace(subtitle) ? $"[{group}] {title}" : $"[{group}] {title} — {subtitle}";
    }

    public string Group { get; }
    public string Id { get; }
    public string Title { get; }
    public string? Subtitle { get; }
    public string Route { get; }
    public string Display { get; }
}
