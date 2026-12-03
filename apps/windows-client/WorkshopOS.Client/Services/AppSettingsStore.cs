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
    string? LastPinUserId { get; set; }
    bool PreferPinLogin { get; set; }
    bool FirstRunComplete { get; set; }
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
    void ClearConnection();
    string? PrinterForKind(string kind);
}

public sealed class AppSettingsStore : IAppSettingsStore
{
    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private sealed class SettingsDto
    {
        public string? ServerUrl { get; set; }
        public string? AccessToken { get; set; }
        public string? RememberedEmail { get; set; }
        public bool RememberEmail { get; set; } = true;
        public string? LastShopName { get; set; }
        public string? ThemeMode { get; set; } = "System";
        public string? AccentColor { get; set; } = "#F08460";
        public string? LastPinUserId { get; set; }
        public bool PreferPinLogin { get; set; }
        public bool FirstRunComplete { get; set; }
        public List<string> RecentServers { get; set; } = new();
        public string? QuotePrinter { get; set; }
        public string? InvoicePrinter { get; set; }
        public string? LabelPrinter { get; set; }
        public string? ReceiptPrinter { get; set; }
        public string? DefaultPrinter { get; set; }
        public bool PreferPrintDialog { get; set; }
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

    public bool FirstRunComplete
    {
        get { lock (Gate) return _data.FirstRunComplete; }
        set { lock (Gate) { _data.FirstRunComplete = value; Save(); } }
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
        get { lock (Gate) return _data.RecentServers.ToList(); }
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
            _data.ServerUrl = url;
            if (!string.IsNullOrWhiteSpace(shopName)) _data.LastShopName = shopName.Trim();
            _data.RecentServers = _data.RecentServers
                .Where(s => !string.Equals(s, url, StringComparison.OrdinalIgnoreCase))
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

    public void ClearConnection()
    {
        lock (Gate)
        {
            var email = _data.RememberEmail ? _data.RememberedEmail : null;
            var remember = _data.RememberEmail;
            var recent = _data.RecentServers;
            var theme = _data.ThemeMode;
            var accent = _data.AccentColor;
            var preferPin = _data.PreferPinLogin;
            var firstRun = _data.FirstRunComplete;
            var quotePrinter = _data.QuotePrinter;
            var invoicePrinter = _data.InvoicePrinter;
            var labelPrinter = _data.LabelPrinter;
            var receiptPrinter = _data.ReceiptPrinter;
            var defaultPrinter = _data.DefaultPrinter;
            var preferDialog = _data.PreferPrintDialog;
            _data = new SettingsDto
            {
                RememberedEmail = email,
                RememberEmail = remember,
                RecentServers = recent,
                ThemeMode = theme,
                AccentColor = accent,
                PreferPinLogin = preferPin,
                FirstRunComplete = firstRun,
                QuotePrinter = quotePrinter,
                InvoicePrinter = invoicePrinter,
                LabelPrinter = labelPrinter,
                ReceiptPrinter = receiptPrinter,
                DefaultPrinter = defaultPrinter,
                PreferPrintDialog = preferDialog,
            };
            Save();
        }
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private SettingsDto Load()
    {
        try
        {
            if (!File.Exists(SettingsFilePath)) return new SettingsDto();
            return JsonSerializer.Deserialize<SettingsDto>(File.ReadAllText(SettingsFilePath), JsonOptions) ?? new SettingsDto();
        }
        catch
        {
            return new SettingsDto();
        }
    }

    private void Save()
    {
        Directory.CreateDirectory(SettingsDirectory);
        File.WriteAllText(SettingsFilePath, JsonSerializer.Serialize(_data, JsonOptions));
    }
}
