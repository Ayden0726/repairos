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
    string? LastPinUserId { get; set; }
    bool PreferPinLogin { get; set; }
    bool FirstRunComplete { get; set; }
    IReadOnlyList<string> RecentServers { get; }
    bool HasServerUrl { get; }
    void RememberServer(string url, string? shopName = null);
    void ClearTokens();
    void ClearConnection();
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
        public string? LastPinUserId { get; set; }
        public bool PreferPinLogin { get; set; }
        public bool FirstRunComplete { get; set; }
        public List<string> RecentServers { get; set; } = new();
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
        get { lock (Gate) return _data.AccessToken; }
        set { lock (Gate) { _data.AccessToken = value; Save(); } }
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

    public IReadOnlyList<string> RecentServers
    {
        get { lock (Gate) return _data.RecentServers.ToList(); }
    }

    public bool HasServerUrl
    {
        get { lock (Gate) return !string.IsNullOrWhiteSpace(_data.ServerUrl); }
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
            var preferPin = _data.PreferPinLogin;
            var firstRun = _data.FirstRunComplete;
            _data = new SettingsDto
            {
                RememberedEmail = email,
                RememberEmail = remember,
                RecentServers = recent,
                ThemeMode = theme,
                PreferPinLogin = preferPin,
                FirstRunComplete = firstRun,
            };
            Save();
        }
    }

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
