using System.Text.Json;
using System.Text.Json.Serialization;

namespace WorkshopOS.Client.Services;

public interface IAppSettingsStore
{
    string? ServerUrl { get; set; }
    string? AccessToken { get; set; }
    string? RememberedEmail { get; set; }
    bool RememberEmail { get; set; }
    string? LastShopName { get; set; }
    string? ThemeMode { get; set; }
    string? AccentColor { get; set; }
    string? InterfaceDensity { get; set; }
    bool PreferHighContrast { get; set; }
    bool PreferReducedMotion { get; set; }
    string? LastPinUserId { get; set; }
    bool PreferPinLogin { get; set; }
    /// <summary>When true, PIN login submits automatically after six digits. Default off.</summary>
    bool AutoSubmitPinAfterSix { get; set; }
    bool FirstRunComplete { get; set; }
    string? SetupWizardDraftJson { get; set; }
    string? QuotePrinter { get; set; }
    string? InvoicePrinter { get; set; }
    string? LabelPrinter { get; set; }
    string? ReceiptPrinter { get; set; }
    string? DefaultPrinter { get; set; }
    bool PreferPrintDialog { get; set; }
    IReadOnlyList<string> RecentServers { get; }
    bool HasServerUrl { get; }
    void RememberServer(string url, string? shopName = null);
    void ClearTokens();
    /// <summary>
    /// Drops the active server connection and tokens while keeping UI prefs, recent servers, and printers.
    /// Client-only — does not call the workshop server.
    /// </summary>
    void ClearConnection();
    /// <summary>
    /// Clears local UI prefs and session tokens. Client-only — does not call the workshop server.
    /// Also clears RecentServers / ServerUrl. Prefer
    /// <see cref="ResetAppearanceAndSessionKeepingServers"/> for Safe Mode recovery that keeps shop URLs.
    /// </summary>
    void ResetLocalClientSettings();
    /// <summary>
    /// Safe Mode recovery: clear session tokens and local appearance/UI prefs, but keep
    /// <c>ServerUrl</c> / <c>RecentServers</c> / shop name so connect still knows the shop.
    /// Client-only — does not call the workshop server.
    /// </summary>
    void ResetAppearanceAndSessionKeepingServers();
    string? PrinterForKind(string kind);
    IReadOnlyList<ShellPinnedNavItem> PinnedNav { get; }
    bool IsNavPinned(string tag);
    void TogglePinnedNav(string tag, string label);
    IReadOnlyList<ShellOpenRecordItem> PersistedOpenRecords { get; }
    void SaveOpenRecords(IEnumerable<ShellOpenRecordItem> tabs);
    DailyHomeDashboardLayout GetHomeDashboardLayout(string? employeeId);
    void SaveHomeDashboardLayout(string? employeeId, DailyHomeDashboardLayout layout);
    void ResetHomeDashboardLayout(string? employeeId);
    string? GetShortcutOverride(string actionId);
    void SetShortcutOverride(string actionId, string? binding);
    void ResetShortcutOverrides();
    bool IsNotificationKindMuted(string kind);
    void SetNotificationKindMuted(string kind, bool muted);
}

public sealed class DailyHomeDashboardLayout
{
    public List<string> Row1Order { get; set; } = HomeDashboardWidgets.DefaultRow1.ToList();
    public List<string> Row2Order { get; set; } = HomeDashboardWidgets.DefaultRow2.ToList();
    public List<string> Hidden { get; set; } = new();
}

public sealed class AppSettingsStore : IAppSettingsStore
{
    /// <summary>Bump when client-settings.json shape needs a one-time migration on Load.</summary>
    public const int CurrentSettingsSchemaVersion = 1;

    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private sealed class SettingsDto
    {
        public int SettingsSchemaVersion { get; set; }
        public string? ServerUrl { get; set; }
        public string? AccessToken { get; set; }
        public string? RememberedEmail { get; set; }
        public bool RememberEmail { get; set; } = true;
        public string? LastShopName { get; set; }
        public string? ThemeMode { get; set; } = "System";
        public string? AccentColor { get; set; } = "#F08460";
        public string? InterfaceDensity { get; set; } = "Comfortable";
        public bool PreferHighContrast { get; set; }
        public bool PreferReducedMotion { get; set; }
        public string? LastPinUserId { get; set; }
        public bool PreferPinLogin { get; set; }
        public bool AutoSubmitPinAfterSix { get; set; }
        public bool FirstRunComplete { get; set; }
        public string? SetupWizardDraftJson { get; set; }
        public List<string> RecentServers { get; set; } = new();
        public string? QuotePrinter { get; set; }
        public string? InvoicePrinter { get; set; }
        public string? LabelPrinter { get; set; }
        public string? ReceiptPrinter { get; set; }
        public string? DefaultPrinter { get; set; }
        public bool PreferPrintDialog { get; set; }
        public List<PinnedNavDto> PinnedNav { get; set; } = new();
        public List<OpenRecordDto> OpenRecords { get; set; } = new();
        public Dictionary<string, HomeDashboardLayoutDto> HomeDashboardByEmployee { get; set; } = new();
        public Dictionary<string, string> ShortcutOverrides { get; set; } = new();
        public List<string> MutedNotificationKinds { get; set; } = new();

        // Obsolete pre-3.1 fields — kept so Load can migrate then drop them on Save.
        [JsonPropertyName("Theme")]
        public string? ObsoleteTheme { get; set; }
        [JsonPropertyName("DarkMode")]
        public bool? ObsoleteDarkMode { get; set; }
        [JsonPropertyName("AuthToken")]
        public string? ObsoleteAuthToken { get; set; }
        [JsonPropertyName("Token")]
        public string? ObsoleteToken { get; set; }
        [JsonPropertyName("RecentServerUrls")]
        public List<string>? ObsoleteRecentServerUrls { get; set; }
    }

    private sealed class HomeDashboardLayoutDto
    {
        public List<string>? Row1Order { get; set; }
        public List<string>? Row2Order { get; set; }
        public List<string>? Hidden { get; set; }
    }

    private sealed class PinnedNavDto
    {
        public string Tag { get; set; } = "";
        public string Label { get; set; } = "";
    }

    private sealed class OpenRecordDto
    {
        public string Kind { get; set; } = "";
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
    }

    public static string SettingsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ClientBrand.SettingsFolderName);

    public static string SettingsFilePath => Path.Combine(SettingsDirectory, "client-settings.json");

    private SettingsDto _data;

    public AppSettingsStore() => _data = Load();

    public string? ServerUrl
    {
        get { lock (Gate) return _data.ServerUrl; }
        set { lock (Gate) { _data.ServerUrl = string.IsNullOrWhiteSpace(value) ? null : value.Trim().TrimEnd('/'); Save(); } }
    }

    public string? AccessToken
    {
        get
        {
            lock (Gate)
            {
                var raw = _data.AccessToken;
                var plain = SecureTokenStore.Unprotect(raw);
                // Migrate legacy plaintext tokens into DPAPI on first read
                if (!string.IsNullOrEmpty(plain) && raw is not null
                    && !raw.StartsWith("dpapi:", StringComparison.Ordinal)
                    && !raw.StartsWith("plain:", StringComparison.Ordinal))
                {
                    _data.AccessToken = SecureTokenStore.Protect(plain);
                    Save();
                }
                return plain;
            }
        }
        set
        {
            lock (Gate)
            {
                _data.AccessToken = SecureTokenStore.Protect(value);
                Save();
            }
        }
    }

    public string? RememberedEmail
    {
        get { lock (Gate) return _data.RememberedEmail; }
        set { lock (Gate) { _data.RememberedEmail = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Save(); } }
    }

    public bool RememberEmail
    {
        get { lock (Gate) return _data.RememberEmail; }
        set { lock (Gate) { _data.RememberEmail = value; Save(); } }
    }

    public string? LastShopName
    {
        get { lock (Gate) return _data.LastShopName; }
        set { lock (Gate) { _data.LastShopName = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Save(); } }
    }

    public string? ThemeMode
    {
        get { lock (Gate) return _data.ThemeMode ?? "System"; }
        set { lock (Gate) { _data.ThemeMode = string.IsNullOrWhiteSpace(value) ? "System" : value.Trim(); Save(); } }
    }

    public string? AccentColor
    {
        get { lock (Gate) return string.IsNullOrWhiteSpace(_data.AccentColor) ? "#F08460" : _data.AccentColor; }
        set { lock (Gate) { _data.AccentColor = string.IsNullOrWhiteSpace(value) ? "#F08460" : value.Trim(); Save(); } }
    }

    public string? InterfaceDensity
    {
        get { lock (Gate) return string.IsNullOrWhiteSpace(_data.InterfaceDensity) ? "Comfortable" : _data.InterfaceDensity; }
        set { lock (Gate) { _data.InterfaceDensity = string.IsNullOrWhiteSpace(value) ? "Comfortable" : value.Trim(); Save(); } }
    }

    public bool PreferHighContrast
    {
        get { lock (Gate) return _data.PreferHighContrast; }
        set { lock (Gate) { _data.PreferHighContrast = value; Save(); } }
    }

    public bool PreferReducedMotion
    {
        get { lock (Gate) return _data.PreferReducedMotion; }
        set { lock (Gate) { _data.PreferReducedMotion = value; Save(); } }
    }

    public string? LastPinUserId
    {
        get { lock (Gate) return _data.LastPinUserId; }
        set { lock (Gate) { _data.LastPinUserId = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Save(); } }
    }

    public bool PreferPinLogin
    {
        get { lock (Gate) return _data.PreferPinLogin; }
        set { lock (Gate) { _data.PreferPinLogin = value; Save(); } }
    }

    public bool AutoSubmitPinAfterSix
    {
        get { lock (Gate) return _data.AutoSubmitPinAfterSix; }
        set { lock (Gate) { _data.AutoSubmitPinAfterSix = value; Save(); } }
    }

    public bool FirstRunComplete
    {
        get { lock (Gate) return _data.FirstRunComplete; }
        set { lock (Gate) { _data.FirstRunComplete = value; Save(); } }
    }

    public string? SetupWizardDraftJson
    {
        get { lock (Gate) return _data.SetupWizardDraftJson; }
        set { lock (Gate) { _data.SetupWizardDraftJson = string.IsNullOrWhiteSpace(value) ? null : value; Save(); } }
    }

    public string? QuotePrinter
    {
        get { lock (Gate) return _data.QuotePrinter; }
        set { lock (Gate) { _data.QuotePrinter = NullIfBlank(value); Save(); } }
    }

    public string? InvoicePrinter
    {
        get { lock (Gate) return _data.InvoicePrinter; }
        set { lock (Gate) { _data.InvoicePrinter = NullIfBlank(value); Save(); } }
    }

    public string? LabelPrinter
    {
        get { lock (Gate) return _data.LabelPrinter; }
        set { lock (Gate) { _data.LabelPrinter = NullIfBlank(value); Save(); } }
    }

    public string? ReceiptPrinter
    {
        get { lock (Gate) return _data.ReceiptPrinter; }
        set { lock (Gate) { _data.ReceiptPrinter = NullIfBlank(value); Save(); } }
    }

    public string? DefaultPrinter
    {
        get { lock (Gate) return _data.DefaultPrinter; }
        set { lock (Gate) { _data.DefaultPrinter = NullIfBlank(value); Save(); } }
    }

    public bool PreferPrintDialog
    {
        get { lock (Gate) return _data.PreferPrintDialog; }
        set { lock (Gate) { _data.PreferPrintDialog = value; Save(); } }
    }

    public IReadOnlyList<string> RecentServers
    {
        get
        {
            lock (Gate)
            {
                EnsureCollections(_data);
                return _data.RecentServers.ToList();
            }
        }
    }

    public bool HasServerUrl
    {
        get { lock (Gate) return !string.IsNullOrWhiteSpace(_data.ServerUrl); }
    }

    public string? PrinterForKind(string kind)
    {
        lock (Gate)
        {
            return kind.ToLowerInvariant() switch
            {
                "a4" or "quote" => _data.QuotePrinter ?? _data.DefaultPrinter,
                "invoice" => _data.InvoicePrinter ?? _data.QuotePrinter ?? _data.DefaultPrinter,
                "receipt" => _data.ReceiptPrinter ?? _data.DefaultPrinter,
                "label" or "job-label" or "test-label" => _data.LabelPrinter ?? _data.DefaultPrinter,
                _ => _data.DefaultPrinter,
            };
        }
    }

    public void RememberServer(string url, string? shopName = null)
    {
        url = ServerDiscovery.NormalizeUrl(url);
        lock (Gate)
        {
            EnsureCollections(_data);
            _data.ServerUrl = url;
            if (!string.IsNullOrWhiteSpace(shopName)) _data.LastShopName = shopName.Trim();
            _data.RecentServers = _data.RecentServers
                .Where(s => !string.IsNullOrWhiteSpace(s)
                            && !string.Equals(s, url, StringComparison.OrdinalIgnoreCase))
                .Prepend(url)
                .Take(5)
                .ToList();
            Save();
        }
    }

    public void ClearTokens()
    {
        lock (Gate)
        {
            _data.AccessToken = null;
            Save();
        }
    }

    public IReadOnlyList<ShellPinnedNavItem> PinnedNav
    {
        get
        {
            lock (Gate)
            {
                EnsureCollections(_data);
                return _data.PinnedNav
                    .Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Tag))
                    .Select(p => new ShellPinnedNavItem { Tag = p.Tag.Trim(), Label = string.IsNullOrWhiteSpace(p.Label) ? p.Tag.Trim() : p.Label.Trim() })
                    .ToList();
            }
        }
    }

    public bool IsNavPinned(string tag)
    {
        tag = (tag ?? "").Trim();
        lock (Gate)
        {
            EnsureCollections(_data);
            return _data.PinnedNav.Any(p => p is not null && string.Equals(p.Tag, tag, StringComparison.OrdinalIgnoreCase));
        }
    }

    public void TogglePinnedNav(string tag, string label)
    {
        tag = (tag ?? "").Trim();
        label = string.IsNullOrWhiteSpace(label) ? tag : label.Trim();
        if (string.IsNullOrWhiteSpace(tag)) return;
        lock (Gate)
        {
            EnsureCollections(_data);
            var idx = _data.PinnedNav.FindIndex(p => p is not null && string.Equals(p.Tag, tag, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0)
                _data.PinnedNav.RemoveAt(idx);
            else
                _data.PinnedNav.Add(new PinnedNavDto { Tag = tag, Label = label });
            Save();
        }
    }

    public IReadOnlyList<ShellOpenRecordItem> PersistedOpenRecords
    {
        get
        {
            lock (Gate)
            {
                EnsureCollections(_data);
                return _data.OpenRecords
                    .Where(r => r is not null)
                    .Select(MapOpenRecord)
                    .Where(r => r is not null)
                    .Cast<ShellOpenRecordItem>()
                    .ToList();
            }
        }
    }

    public void SaveOpenRecords(IEnumerable<ShellOpenRecordItem> tabs)
    {
        lock (Gate)
        {
            EnsureCollections(_data);
            _data.OpenRecords = tabs
                .Take(8)
                .Select(t => new OpenRecordDto
                {
                    Kind = t.Kind.ToString(),
                    Id = t.Id,
                    Title = t.Title,
                })
                .ToList();
            Save();
        }
    }

    public DailyHomeDashboardLayout GetHomeDashboardLayout(string? employeeId)
    {
        var key = NormalizeEmployeeKey(employeeId);
        lock (Gate)
        {
            EnsureCollections(_data);
            if (!_data.HomeDashboardByEmployee.TryGetValue(key, out var raw) || raw is null)
                return DefaultHomeDashboardLayout();
            return SanitizeLayout(raw);
        }
    }

    public void SaveHomeDashboardLayout(string? employeeId, DailyHomeDashboardLayout layout)
    {
        var key = NormalizeEmployeeKey(employeeId);
        lock (Gate)
        {
            EnsureCollections(_data);
            _data.HomeDashboardByEmployee[key] = new HomeDashboardLayoutDto
            {
                Row1Order = layout.Row1Order?.ToList() ?? HomeDashboardWidgets.DefaultRow1.ToList(),
                Row2Order = layout.Row2Order?.ToList() ?? HomeDashboardWidgets.DefaultRow2.ToList(),
                Hidden = (layout.Hidden ?? new List<string>())
                    .Where(h => !string.IsNullOrWhiteSpace(h))
                    .Select(h => h.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList(),
            };
            Save();
        }
    }

    public void ResetHomeDashboardLayout(string? employeeId)
    {
        var key = NormalizeEmployeeKey(employeeId);
        lock (Gate)
        {
            EnsureCollections(_data);
            _data.HomeDashboardByEmployee.Remove(key);
            Save();
        }
    }

    public string? GetShortcutOverride(string actionId)
    {
        actionId = (actionId ?? "").Trim();
        if (string.IsNullOrWhiteSpace(actionId)) return null;
        lock (Gate)
        {
            EnsureCollections(_data);
            return _data.ShortcutOverrides.TryGetValue(actionId, out var binding) && !string.IsNullOrWhiteSpace(binding)
                ? binding.Trim()
                : null;
        }
    }

    public void SetShortcutOverride(string actionId, string? binding)
    {
        actionId = (actionId ?? "").Trim();
        if (string.IsNullOrWhiteSpace(actionId)) return;
        lock (Gate)
        {
            EnsureCollections(_data);
            if (string.IsNullOrWhiteSpace(binding))
                _data.ShortcutOverrides.Remove(actionId);
            else
                _data.ShortcutOverrides[actionId] = binding.Trim();
            Save();
        }
    }

    public void ResetShortcutOverrides()
    {
        lock (Gate)
        {
            EnsureCollections(_data);
            _data.ShortcutOverrides.Clear();
            Save();
        }
    }

    public bool IsNotificationKindMuted(string kind)
    {
        kind = (kind ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(kind)) return false;
        lock (Gate)
        {
            EnsureCollections(_data);
            return _data.MutedNotificationKinds.Any(k => string.Equals(k, kind, StringComparison.OrdinalIgnoreCase));
        }
    }

    public void SetNotificationKindMuted(string kind, bool muted)
    {
        kind = (kind ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(kind)) return;
        lock (Gate)
        {
            EnsureCollections(_data);
            var idx = _data.MutedNotificationKinds.FindIndex(k => string.Equals(k, kind, StringComparison.OrdinalIgnoreCase));
            if (muted)
            {
                if (idx < 0) _data.MutedNotificationKinds.Add(kind);
            }
            else if (idx >= 0)
                _data.MutedNotificationKinds.RemoveAt(idx);
            Save();
        }
    }

    private static string NormalizeEmployeeKey(string? employeeId) =>
        string.IsNullOrWhiteSpace(employeeId) ? "_default" : employeeId.Trim();

    private static DailyHomeDashboardLayout DefaultHomeDashboardLayout() => new()
    {
        Row1Order = HomeDashboardWidgets.DefaultRow1.ToList(),
        Row2Order = HomeDashboardWidgets.DefaultRow2.ToList(),
        Hidden = new List<string>(),
    };

    private static DailyHomeDashboardLayout SanitizeLayout(HomeDashboardLayoutDto raw)
    {
        var hidden = (raw.Hidden ?? new List<string>())
            .Where(h => !string.IsNullOrWhiteSpace(h))
            .Select(h => h.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new DailyHomeDashboardLayout
        {
            Row1Order = NormalizeOrder(raw.Row1Order, HomeDashboardWidgets.DefaultRow1),
            Row2Order = NormalizeOrder(raw.Row2Order, HomeDashboardWidgets.DefaultRow2),
            Hidden = hidden,
        };
    }

    private static List<string> NormalizeOrder(IReadOnlyList<string>? saved, string[] defaults)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        if (saved is not null)
        {
            foreach (var id in saved)
            {
                if (string.IsNullOrWhiteSpace(id)) continue;
                var key = id.Trim();
                if (!defaults.Contains(key, StringComparer.OrdinalIgnoreCase)) continue;
                if (!seen.Add(key)) continue;
                result.Add(key);
            }
        }
        foreach (var d in defaults)
        {
            if (seen.Add(d)) result.Add(d);
        }
        return result;
    }

    private static ShellOpenRecordItem? MapOpenRecord(OpenRecordDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Id)) return null;
        if (!Enum.TryParse<ShellOpenRecordKind>(dto.Kind, true, out var kind)) return null;
        return new ShellOpenRecordItem
        {
            Kind = kind,
            Id = dto.Id.Trim(),
            Title = string.IsNullOrWhiteSpace(dto.Title) ? dto.Id.Trim() : dto.Title.Trim(),
        };
    }

    public void ClearConnection()
    {
        lock (Gate)
        {
            EnsureCollections(_data);
            var email = _data.RememberEmail ? _data.RememberedEmail : null;
            var remember = _data.RememberEmail;
            var recent = _data.RecentServers.ToList();
            var pinned = _data.PinnedNav.ToList();
            var openRecords = _data.OpenRecords.ToList();
            var homeDashboard = new Dictionary<string, HomeDashboardLayoutDto>(_data.HomeDashboardByEmployee);
            var shortcutOverrides = new Dictionary<string, string>(_data.ShortcutOverrides);
            var mutedNotifications = _data.MutedNotificationKinds.ToList();
            var theme = _data.ThemeMode;
            var accent = _data.AccentColor;
            var density = _data.InterfaceDensity;
            var highContrast = _data.PreferHighContrast;
            var reducedMotion = _data.PreferReducedMotion;
            var preferPin = _data.PreferPinLogin;
            var autoSubmitPin = _data.AutoSubmitPinAfterSix;
            var firstRun = _data.FirstRunComplete;
            var wizardDraft = _data.SetupWizardDraftJson;
            var quotePrinter = _data.QuotePrinter;
            var invoicePrinter = _data.InvoicePrinter;
            var labelPrinter = _data.LabelPrinter;
            var receiptPrinter = _data.ReceiptPrinter;
            var defaultPrinter = _data.DefaultPrinter;
            var preferDialog = _data.PreferPrintDialog;
            _data = new SettingsDto
            {
                SettingsSchemaVersion = CurrentSettingsSchemaVersion,
                RememberedEmail = email,
                RememberEmail = remember,
                RecentServers = recent,
                ThemeMode = theme,
                AccentColor = accent,
                InterfaceDensity = density,
                PreferHighContrast = highContrast,
                PreferReducedMotion = reducedMotion,
                PreferPinLogin = preferPin,
                AutoSubmitPinAfterSix = autoSubmitPin,
                FirstRunComplete = firstRun,
                SetupWizardDraftJson = wizardDraft,
                QuotePrinter = quotePrinter,
                InvoicePrinter = invoicePrinter,
                LabelPrinter = labelPrinter,
                ReceiptPrinter = receiptPrinter,
                DefaultPrinter = defaultPrinter,
                PreferPrintDialog = preferDialog,
                PinnedNav = pinned,
                OpenRecords = openRecords,
                HomeDashboardByEmployee = homeDashboard,
                ShortcutOverrides = shortcutOverrides,
                MutedNotificationKinds = mutedNotifications,
            };
            EnsureCollections(_data);
            Save();
        }
    }

    public void ResetLocalClientSettings()
    {
        lock (Gate)
        {
            // Full local wipe of prefs/tokens/servers. Client-only — no server API calls.
            _data = new SettingsDto
            {
                SettingsSchemaVersion = CurrentSettingsSchemaVersion,
            };
            EnsureCollections(_data);
            Save();
        }
    }

    public void ResetAppearanceAndSessionKeepingServers()
    {
        lock (Gate)
        {
            EnsureCollections(_data);
            var serverUrl = _data.ServerUrl;
            var lastShop = _data.LastShopName;
            var recent = _data.RecentServers.ToList();
            var firstRun = _data.FirstRunComplete;
            var email = _data.RememberEmail ? _data.RememberedEmail : null;
            var remember = _data.RememberEmail;
            var quotePrinter = _data.QuotePrinter;
            var invoicePrinter = _data.InvoicePrinter;
            var labelPrinter = _data.LabelPrinter;
            var receiptPrinter = _data.ReceiptPrinter;
            var defaultPrinter = _data.DefaultPrinter;
            var preferDialog = _data.PreferPrintDialog;
            _data = new SettingsDto
            {
                SettingsSchemaVersion = CurrentSettingsSchemaVersion,
                ServerUrl = serverUrl,
                LastShopName = lastShop,
                RecentServers = recent,
                FirstRunComplete = firstRun,
                RememberedEmail = email,
                RememberEmail = remember,
                QuotePrinter = quotePrinter,
                InvoicePrinter = invoicePrinter,
                LabelPrinter = labelPrinter,
                ReceiptPrinter = receiptPrinter,
                DefaultPrinter = defaultPrinter,
                PreferPrintDialog = preferDialog,
                // Appearance + session cleared (defaults apply):
                ThemeMode = "System",
                AccentColor = "#F08460",
                InterfaceDensity = "Comfortable",
                PreferHighContrast = false,
                PreferReducedMotion = false,
                AccessToken = null,
                LastPinUserId = null,
                PreferPinLogin = false,
                AutoSubmitPinAfterSix = false,
                SetupWizardDraftJson = null,
                PinnedNav = new List<PinnedNavDto>(),
                OpenRecords = new List<OpenRecordDto>(),
                HomeDashboardByEmployee = new Dictionary<string, HomeDashboardLayoutDto>(),
                ShortcutOverrides = new Dictionary<string, string>(),
                MutedNotificationKinds = new List<string>(),
            };
            EnsureCollections(_data);
            Save();
        }
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// System.Text.Json sets collection properties to null when the JSON value is null,
    /// even when the C# property has a <c>= new()</c> initializer. Guard every load/use.
    /// </summary>
    private static void EnsureCollections(SettingsDto data)
    {
        data.RecentServers ??= new List<string>();
        data.PinnedNav ??= new List<PinnedNavDto>();
        data.OpenRecords ??= new List<OpenRecordDto>();
        data.HomeDashboardByEmployee ??= new Dictionary<string, HomeDashboardLayoutDto>();
        data.ShortcutOverrides ??= new Dictionary<string, string>();
        data.MutedNotificationKinds ??= new List<string>();
    }

    /// <summary>
    /// Migrate obsolete field names / missing defaults into the current schema.
    /// Returns true when the on-disk file should be rewritten.
    /// </summary>
    private static bool MigrateObsoleteFields(SettingsDto data)
    {
        var dirty = false;

        if (string.IsNullOrWhiteSpace(data.AccessToken))
        {
            var legacy = data.ObsoleteAuthToken ?? data.ObsoleteToken;
            if (!string.IsNullOrWhiteSpace(legacy))
            {
                data.AccessToken = legacy;
                dirty = true;
            }
        }
        data.ObsoleteAuthToken = null;
        data.ObsoleteToken = null;

        if (string.IsNullOrWhiteSpace(data.ThemeMode))
        {
            if (!string.IsNullOrWhiteSpace(data.ObsoleteTheme))
            {
                data.ThemeMode = data.ObsoleteTheme.Trim();
                dirty = true;
            }
            else if (data.ObsoleteDarkMode == true)
            {
                data.ThemeMode = "Dark";
                dirty = true;
            }
            else
            {
                data.ThemeMode = "System";
                dirty = true;
            }
        }
        data.ObsoleteTheme = null;
        data.ObsoleteDarkMode = null;

        if (data.ObsoleteRecentServerUrls is { Count: > 0 })
        {
            EnsureCollections(data);
            foreach (var url in data.ObsoleteRecentServerUrls)
            {
                if (string.IsNullOrWhiteSpace(url)) continue;
                var normalized = url.Trim().TrimEnd('/');
                if (data.RecentServers.Any(s => string.Equals(s, normalized, StringComparison.OrdinalIgnoreCase)))
                    continue;
                data.RecentServers.Add(normalized);
                dirty = true;
            }
        }
        data.ObsoleteRecentServerUrls = null;

        if (string.IsNullOrWhiteSpace(data.AccentColor))
        {
            data.AccentColor = "#F08460";
            dirty = true;
        }
        if (string.IsNullOrWhiteSpace(data.InterfaceDensity))
        {
            data.InterfaceDensity = "Comfortable";
            dirty = true;
        }

        // Drop blank recent entries that would break typed UI lists later.
        EnsureCollections(data);
        var cleaned = data.RecentServers
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim().TrimEnd('/'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .ToList();
        if (cleaned.Count != data.RecentServers.Count
            || !cleaned.SequenceEqual(data.RecentServers, StringComparer.OrdinalIgnoreCase))
        {
            data.RecentServers = cleaned;
            dirty = true;
        }

        if (data.SettingsSchemaVersion < CurrentSettingsSchemaVersion)
        {
            data.SettingsSchemaVersion = CurrentSettingsSchemaVersion;
            dirty = true;
        }

        return dirty;
    }

    private SettingsDto Load()
    {
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                var fresh = new SettingsDto { SettingsSchemaVersion = CurrentSettingsSchemaVersion };
                EnsureCollections(fresh);
                return fresh;
            }
            var loaded = JsonSerializer.Deserialize<SettingsDto>(File.ReadAllText(SettingsFilePath), JsonOptions)
                         ?? new SettingsDto();
            EnsureCollections(loaded);
            var dirty = MigrateObsoleteFields(loaded);
            if (dirty)
            {
                // Persist migration atomically before the store is used.
                WriteAtomic(loaded);
            }
            return loaded;
        }
        catch
        {
            var fallback = new SettingsDto { SettingsSchemaVersion = CurrentSettingsSchemaVersion };
            EnsureCollections(fallback);
            return fallback;
        }
    }

    private void Save()
    {
        EnsureCollections(_data);
        if (_data.SettingsSchemaVersion < CurrentSettingsSchemaVersion)
            _data.SettingsSchemaVersion = CurrentSettingsSchemaVersion;
        // Drop obsolete bags so they are not rewritten.
        _data.ObsoleteTheme = null;
        _data.ObsoleteDarkMode = null;
        _data.ObsoleteAuthToken = null;
        _data.ObsoleteToken = null;
        _data.ObsoleteRecentServerUrls = null;
        WriteAtomic(_data);
    }

    /// <summary>Write settings via temp file + replace to avoid truncated JSON on crash/power loss.</summary>
    private static void WriteAtomic(SettingsDto data)
    {
        Directory.CreateDirectory(SettingsDirectory);
        var json = JsonSerializer.Serialize(data, JsonOptions);
        var tempPath = SettingsFilePath + ".tmp";
        var backupPath = SettingsFilePath + ".bak";
        File.WriteAllText(tempPath, json);
        if (File.Exists(SettingsFilePath))
        {
            try
            {
                File.Replace(tempPath, SettingsFilePath, backupPath, ignoreMetadataErrors: true);
                try { File.Delete(backupPath); } catch { /* best-effort */ }
                return;
            }
            catch
            {
                // Fall through to Move on platforms / locks where Replace fails.
            }
        }
        File.Move(tempPath, SettingsFilePath, overwrite: true);
    }
}
