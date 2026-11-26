using System.Text.Json;
using System.Text.Json.Serialization;

namespace WorkshopOS.Client.Services;

public interface IAppSettingsStore
{
    string? ServerUrl { get; set; }
    string? AccessToken { get; set; }
    string? RememberedEmail { get; set; }
    bool RememberEmail { get; set; }
    bool HasServerUrl { get; }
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

    public bool HasServerUrl
    {
        get { lock (Gate) return !string.IsNullOrWhiteSpace(_data.ServerUrl); }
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
            _data = new SettingsDto { RememberedEmail = email, RememberEmail = remember };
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
