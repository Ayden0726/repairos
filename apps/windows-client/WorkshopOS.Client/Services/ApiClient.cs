using System.Text.Json;
using System.Text.Json.Serialization;

namespace WorkshopOS.Client.Services;

public interface IAppSettingsStore
{
    string? ServerUrl { get; set; }
    string? AccessToken { get; set; }
    string? RefreshToken { get; set; }
    /// <summary>App appearance: Dark (default), Light, or System. Survives ClearConnection.</summary>
    string Theme { get; set; }
    /// <summary>Launch WorkshopOS at Windows sign-in. Survives ClearConnection.</summary>
    bool StartWithWindows { get; set; }
    /// <summary>Last sign-in email when RememberEmail is on. Survives ClearConnection.</summary>
    string? RememberedEmail { get; set; }
    /// <summary>When true, RememberedEmail is kept across sign-out / ClearConnection.</summary>
    bool RememberEmail { get; set; }
    /// <summary>Comma-separated beginner tip keys dismissed on this PC.</summary>
    string DismissedTips { get; set; }
    bool HasServerUrl { get; }
    void ClearTokens();
    /// <summary>Clears connection persistence (JSON tokens/URL, WinRT LocalSettings, PasswordVault). Keeps Theme, StartWithWindows, remembered email, and dismissed tips.</summary>
    void ClearConnection();
    bool IsTipDismissed(string tipKey);
    void DismissTip(string tipKey);
}

/// <summary>
/// Persists client connection state under %LOCALAPPDATA%\WorkshopOS\client-settings.json
/// so users can reset without digging into WinRT LocalSettings.
/// </summary>
public sealed class AppSettingsStore : IAppSettingsStore
{
    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static string[] CredentialResources =>
    [
        ClientBrand.PasswordVaultResource,
        ClientBrand.PasswordVaultUserName,
        $"{ClientBrand.PasswordVaultResource}.AccessToken",
        $"{ClientBrand.PasswordVaultResource}.RefreshToken",
        $"{ClientBrand.PasswordVaultResource}.ServerUrl",
        // Legacy release names — still cleared so upgrades do not leave stale secrets.
        "WorkshopOS",
        "WorkshopOS.Client",
        "WorkshopOS.AccessToken",
        "WorkshopOS.RefreshToken",
        "WorkshopOS.ServerUrl"
    ];

    private sealed class SettingsDto
    {
        public string? ServerUrl { get; set; }
        public string? AccessToken { get; set; }
        public string? RefreshToken { get; set; }
        public string Theme { get; set; } = "Dark";
        public bool StartWithWindows { get; set; }
        public string? RememberedEmail { get; set; }
        public bool RememberEmail { get; set; } = true;
        public string DismissedTips { get; set; } = string.Empty;
    }

    public static string SettingsDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            ClientBrand.SettingsFolderName);

    public static string SettingsFilePath => Path.Combine(SettingsDirectory, "client-settings.json");

    private SettingsDto _data;

    public AppSettingsStore()
    {
        // Never resurrect a dead URL from WinRT LocalSettings into JSON.
        // Stale LocalSettings were the 1.2.0→1.2.1 hang vector after "clearing" the folder.
        ClearWinRtLocalSettings();
        ClearPasswordVault();
        _data = Load();
    }

    public string? ServerUrl
    {
        get { lock (Gate) return _data.ServerUrl; }
        set { lock (Gate) { _data.ServerUrl = value; Save(); } }
    }

    public string? AccessToken
    {
        get { lock (Gate) return _data.AccessToken; }
        set { lock (Gate) { _data.AccessToken = value; Save(); } }
    }

    public string? RefreshToken
    {
        get { lock (Gate) return _data.RefreshToken; }
        set { lock (Gate) { _data.RefreshToken = value; Save(); } }
    }

    public string Theme
    {
        get
        {
            lock (Gate)
            {
                var t = _data.Theme;
                // Unset / blank → Dark (readable default; avoids light-on-light first run).
                return string.IsNullOrWhiteSpace(t) ? "Dark" : t;
            }
        }
        set
        {
            lock (Gate)
            {
                var v = string.IsNullOrWhiteSpace(value) ? "Dark" : value.Trim();
                if (v is not ("System" or "Light" or "Dark")) v = "Dark";
                _data.Theme = v;
                Save();
            }
        }
    }

    public bool StartWithWindows
    {
        get { lock (Gate) return _data.StartWithWindows; }
        set { lock (Gate) { _data.StartWithWindows = value; Save(); } }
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

    public string DismissedTips
    {
        get { lock (Gate) return _data.DismissedTips ?? string.Empty; }
        set { lock (Gate) { _data.DismissedTips = value ?? string.Empty; Save(); } }
    }

    public bool IsTipDismissed(string tipKey)
    {
        if (string.IsNullOrWhiteSpace(tipKey)) return false;
        var key = tipKey.Trim();
        lock (Gate)
        {
            return (_data.DismissedTips ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(t => string.Equals(t, key, StringComparison.OrdinalIgnoreCase));
        }
    }

    public void DismissTip(string tipKey)
    {
        if (string.IsNullOrWhiteSpace(tipKey)) return;
        var key = tipKey.Trim();
        lock (Gate)
        {
            var set = (_data.DismissedTips ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!set.Add(key)) return;
            _data.DismissedTips = string.Join(',', set);
            Save();
        }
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
            _data.RefreshToken = null;
            Save();
        }
        ClearPasswordVault();
    }

    public void ClearConnection()
    {
        lock (Gate)
        {
            var keepTheme = string.IsNullOrWhiteSpace(_data.Theme) ? "Dark" : _data.Theme;
            var keepStartup = _data.StartWithWindows;
            var keepRemember = _data.RememberEmail;
            var keepEmail = keepRemember ? _data.RememberedEmail : null;
            var keepTips = _data.DismissedTips ?? string.Empty;
            _data = new SettingsDto
            {
                Theme = keepTheme,
                StartWithWindows = keepStartup,
                RememberEmail = keepRemember,
                RememberedEmail = keepEmail,
                DismissedTips = keepTips
            };
            try
            {
                if (File.Exists(SettingsFilePath))
                    File.Delete(SettingsFilePath);
                if (Directory.Exists(SettingsDirectory))
                {
                    foreach (var f in Directory.EnumerateFiles(SettingsDirectory, "*", SearchOption.AllDirectories))
                    {
                        try { File.Delete(f); } catch { /* best-effort */ }
                    }
                }
                Save();
            }
            catch
            {
                try { Save(); } catch { /* ignore */ }
            }
        }
        ClearWinRtLocalSettings();
        ClearPasswordVault();
        ClearWinRtApplicationData();
    }

    private static SettingsDto Load()
    {
        try
        {
            if (!File.Exists(SettingsFilePath)) return new SettingsDto();
            var json = File.ReadAllText(SettingsFilePath);
            return JsonSerializer.Deserialize<SettingsDto>(json, JsonOptions) ?? new SettingsDto();
        }
        catch
        {
            return new SettingsDto();
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            var json = JsonSerializer.Serialize(_data, JsonOptions);
            var tmp = SettingsFilePath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Copy(tmp, SettingsFilePath, overwrite: true);
            File.Delete(tmp);
        }
        catch
        {
            /* best-effort persistence */
        }
    }

    private static void ClearWinRtLocalSettings()
    {
        try
        {
            var local = Windows.Storage.ApplicationData.Current.LocalSettings.Values;
            local.Remove(nameof(ServerUrl));
            local.Remove(nameof(AccessToken));
            local.Remove(nameof(RefreshToken));
            // Sweep any leftover connection-related keys from older builds.
            var toRemove = new List<string>();
            foreach (var entry in local)
            {
                if (entry.Key is not string s) continue;
                if (s.Contains("WorkshopOS", StringComparison.OrdinalIgnoreCase) ||
                    s.Contains("ServerUrl", StringComparison.OrdinalIgnoreCase) ||
                    s.Contains("AccessToken", StringComparison.OrdinalIgnoreCase) ||
                    s.Contains("RefreshToken", StringComparison.OrdinalIgnoreCase))
                    toRemove.Add(s);
            }
            foreach (var key in toRemove)
                local.Remove(key);
        }
        catch
        {
            /* unpackaged / no WinRT identity — ignore */
        }
    }

    private static void ClearWinRtApplicationData()
    {
        try
        {
            Windows.Storage.ApplicationData.Current.LocalSettings.Values.Clear();
        }
        catch
        {
            /* ignore */
        }
    }

    private static void ClearPasswordVault()
    {
        try
        {
            var vault = new Windows.Security.Credentials.PasswordVault();
            foreach (var resource in CredentialResources)
            {
                try
                {
                    foreach (var cred in vault.FindAllByResource(resource))
                    {
                        try { vault.Remove(cred); } catch { /* ignore */ }
                    }
                }
                catch
                {
                    /* FindAllByResource throws if none */
                }
            }
        }
        catch
        {
            /* PasswordVault unavailable — ignore */
        }
    }
}

public sealed class AuthSession
{
    public WorkshopOS.Contracts.Auth.UserDto? User { get; set; }
    public bool IsAuthenticated => User is not null;
}

public sealed class ApiClient
{
    private readonly IAppSettingsStore _settings;
    private readonly OfflineQueueStore _offlineQueue;
    private readonly AuthSession _session;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>Default per-request budget for API calls (avoids multi-minute hangs).</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);

    /// <summary>Short budget used during bootstrap so the connect UI appears quickly.</summary>
    public static readonly TimeSpan BootstrapTimeout = TimeSpan.FromSeconds(4);

    public ApiClient(IAppSettingsStore settings, AuthSession session, OfflineQueueStore offlineQueue)
    {
        _settings = settings;
        _session = session;
        _offlineQueue = offlineQueue;
    }

    public int OfflineQueueCount => _offlineQueue.Count;

    public async Task<string> FlushOfflineQueueAsync(CancellationToken ct = default)
    {
        var pending = _offlineQueue.Peek();
        if (pending.Count == 0) return "Offline queue is empty.";

        var push = _offlineQueue.ToPushRequest();
        try
        {
            var result = await PostAsync<WorkshopOS.Contracts.Operations.SyncPushRequest, WorkshopOS.Contracts.Operations.SyncPushResponse>(
                "api/sync/push", push, ct);
            var applied = result.Results.Count(r => r.Status is "Applied" or "Duplicate");
            // Replay successful mutations against live endpoints when still queued locally
            var remaining = new List<OfflineQueuedMutation>();
            foreach (var m in pending)
            {
                var ack = result.Results.FirstOrDefault(r => r.ClientMutationId == m.ClientMutationId);
                if (ack is null || ack.Status is "Rejected")
                {
                    remaining.Add(m);
                    continue;
                }
                try
                {
                    await ReplayMutationAsync(m, ct);
                }
                catch
                {
                    remaining.Add(m);
                }
            }
            _offlineQueue.Replace(remaining);
            return $"Synced {applied} · {remaining.Count} still queued.";
        }
        catch (Exception ex)
        {
            return $"Sync push failed: {ex.Message}";
        }
    }

    private async Task ReplayMutationAsync(OfflineQueuedMutation m, CancellationToken ct)
    {
        using var http = CreateClient();
        using var content = m.BodyJson is null
            ? null
            : new StringContent(m.BodyJson, System.Text.Encoding.UTF8, "application/json");
        using var response = m.Method.ToUpperInvariant() switch
        {
            "PUT" => await http.PutAsync(m.Path.TrimStart('/'), content, ct),
            "DELETE" => await http.DeleteAsync(m.Path.TrimStart('/'), ct),
            _ => await http.PostAsync(m.Path.TrimStart('/'), content, ct)
        };
        // 2xx or conflict/duplicate is fine after ack
        if ((int)response.StatusCode >= 500)
            throw new InvalidOperationException($"Replay failed {(int)response.StatusCode}");
    }

    private void QueueIfOffline(Exception ex, string method, string path, string? bodyJson)
    {
        if (ex is HttpRequestException or TaskCanceledException)
            _offlineQueue.Enqueue(method, path.StartsWith('/') ? path : "/" + path, bodyJson);
    }

    public bool HasServer => !string.IsNullOrWhiteSpace(_settings.ServerUrl);

    private HttpClient CreateClient(TimeSpan? timeout = null)
    {
        if (string.IsNullOrWhiteSpace(_settings.ServerUrl))
            throw new InvalidOperationException("Server URL is not configured.");
        var http = new HttpClient
        {
            BaseAddress = new Uri(_settings.ServerUrl.TrimEnd('/') + "/"),
            Timeout = timeout ?? DefaultTimeout
        };
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        if (!string.IsNullOrWhiteSpace(_settings.AccessToken))
            http.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _settings.AccessToken);
        return http;
    }

    public async Task<T> GetAsync<T>(string path, CancellationToken ct = default, TimeSpan? timeout = null)
    {
        using var http = CreateClient(timeout);
        using var response = await http.GetAsync(path, ct);
        await EnsureSuccess(response);
        return (await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct))!;
    }

    public async Task<string> GetRawAsync(string path, CancellationToken ct = default)
    {
        using var http = CreateClient();
        using var response = await http.GetAsync(path, ct);
        await EnsureSuccess(response);
        return await response.Content.ReadAsStringAsync(ct);
    }

    public async Task<TResponse> PostAsync<TRequest, TResponse>(string path, TRequest body, CancellationToken ct = default)
    {
        try
        {
            using var http = CreateClient();
            using var response = await http.PostAsJsonAsync(path, body, JsonOptions, ct);
            await EnsureSuccess(response);
            return (await response.Content.ReadFromJsonAsync<TResponse>(JsonOptions, ct))!;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            QueueIfOffline(ex, "POST", path, JsonSerializer.Serialize(body, JsonOptions));
            throw new InvalidOperationException("Offline — change queued and will sync when the server is reachable.", ex);
        }
    }

    public async Task PostAsync<TRequest>(string path, TRequest body, CancellationToken ct = default)
    {
        try
        {
            using var http = CreateClient();
            using var response = await http.PostAsJsonAsync(path, body, JsonOptions, ct);
            await EnsureSuccess(response);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            QueueIfOffline(ex, "POST", path, JsonSerializer.Serialize(body, JsonOptions));
            throw new InvalidOperationException("Offline — change queued and will sync when the server is reachable.", ex);
        }
    }

    public async Task PostAsync(string path, CancellationToken ct = default)
    {
        try
        {
            using var http = CreateClient();
            using var response = await http.PostAsync(path, content: null, ct);
            await EnsureSuccess(response);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            QueueIfOffline(ex, "POST", path, null);
            throw new InvalidOperationException("Offline — change queued and will sync when the server is reachable.", ex);
        }
    }

    public async Task<TResponse> PostAsync<TResponse>(string path, CancellationToken ct = default)
    {
        try
        {
            using var http = CreateClient();
            using var response = await http.PostAsync(path, content: null, ct);
            await EnsureSuccess(response);
            return (await response.Content.ReadFromJsonAsync<TResponse>(JsonOptions, ct))!;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            QueueIfOffline(ex, "POST", path, null);
            throw new InvalidOperationException("Offline — change queued and will sync when the server is reachable.", ex);
        }
    }

    public async Task<TResponse> PutAsync<TRequest, TResponse>(string path, TRequest body, CancellationToken ct = default)
    {
        try
        {
            using var http = CreateClient();
            using var response = await http.PutAsJsonAsync(path, body, JsonOptions, ct);
            await EnsureSuccess(response);
            return (await response.Content.ReadFromJsonAsync<TResponse>(JsonOptions, ct))!;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            QueueIfOffline(ex, "PUT", path, JsonSerializer.Serialize(body, JsonOptions));
            throw new InvalidOperationException("Offline — change queued and will sync when the server is reachable.", ex);
        }
    }

    public async Task PutAsync<TRequest>(string path, TRequest body, CancellationToken ct = default)
    {
        try
        {
            using var http = CreateClient();
            using var response = await http.PutAsJsonAsync(path, body, JsonOptions, ct);
            await EnsureSuccess(response);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            QueueIfOffline(ex, "PUT", path, JsonSerializer.Serialize(body, JsonOptions));
            throw new InvalidOperationException("Offline — change queued and will sync when the server is reachable.", ex);
        }
    }

    public async Task DeleteAsync(string path, CancellationToken ct = default)
    {
        try
        {
            using var http = CreateClient();
            using var response = await http.DeleteAsync(path, ct);
            await EnsureSuccess(response);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            QueueIfOffline(ex, "DELETE", path, null);
            throw new InvalidOperationException("Offline — change queued and will sync when the server is reachable.", ex);
        }
    }

    public async Task<WorkshopOS.Contracts.Common.HealthDto> HealthAsync(CancellationToken ct = default, TimeSpan? timeout = null) =>
        await GetAsync<WorkshopOS.Contracts.Common.HealthDto>("api/health", ct, timeout);

    public async Task<WorkshopOS.Contracts.Auth.SetupStatusDto> SetupStatusAsync(CancellationToken ct = default, TimeSpan? timeout = null) =>
        await GetAsync<WorkshopOS.Contracts.Auth.SetupStatusDto>("api/setup/status", ct, timeout);

    public Task CompleteSetupAsync(WorkshopOS.Contracts.Auth.SetupRequest request, CancellationToken ct = default) =>
        PostAsync("api/setup", request, ct);

    public Task<WorkshopOS.Contracts.Auth.FactoryWipeResultDto> FactoryWipeAsync(
        int confirmYesCount,
        string confirmPhrase,
        string password,
        CancellationToken ct = default) =>
        PostAsync<WorkshopOS.Contracts.Auth.FactoryWipeRequest, WorkshopOS.Contracts.Auth.FactoryWipeResultDto>(
            "api/setup/factory-wipe",
            new(confirmYesCount, confirmPhrase, password),
            ct);

    public async Task<WorkshopOS.Contracts.Auth.AuthResponse> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        var auth = await PostAsync<WorkshopOS.Contracts.Auth.LoginRequest, WorkshopOS.Contracts.Auth.AuthResponse>(
            "api/auth/login", new(email, password), ct);
        ApplyAuth(auth, email);
        return auth;
    }

    public async Task<WorkshopOS.Contracts.Auth.AuthResponse> LoginWithPinAsync(string pin, CancellationToken ct = default)
    {
        var auth = await PostAsync<WorkshopOS.Contracts.Auth.PinLoginRequest, WorkshopOS.Contracts.Auth.AuthResponse>(
            "api/auth/login/pin", new(pin), ct);
        ApplyAuth(auth, rememberedEmail: null);
        return auth;
    }

    public Task SetPinAsync(string? pin, CancellationToken ct = default) =>
        PutAsync("api/auth/pin", new WorkshopOS.Contracts.Auth.SetPinRequest(pin), ct);

    private void ApplyAuth(WorkshopOS.Contracts.Auth.AuthResponse auth, string? rememberedEmail)
    {
        _settings.AccessToken = auth.AccessToken;
        _settings.RefreshToken = auth.RefreshToken;
        if (rememberedEmail is not null)
        {
            if (_settings.RememberEmail)
                _settings.RememberedEmail = rememberedEmail;
            else
                _settings.RememberedEmail = null;
        }
        _session.User = auth.User;
    }

    public async Task LogoutAsync(CancellationToken ct = default)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(_settings.RefreshToken))
                await PostAsync("api/auth/logout", new WorkshopOS.Contracts.Auth.LogoutRequest(_settings.RefreshToken), ct);
        }
        catch { /* still clear local */ }
        _settings.ClearTokens();
        _session.User = null;
    }

    private static async Task EnsureSuccess(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        var body = await response.Content.ReadAsStringAsync();
        string message = string.IsNullOrWhiteSpace(body)
            ? $"{(int)response.StatusCode} {response.ReasonPhrase}"
            : body;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("title", out var title))
                message = title.GetString() ?? message;
            if (doc.RootElement.TryGetProperty("detail", out var detailProp) &&
                detailProp.ValueKind == JsonValueKind.String)
            {
                var d = detailProp.GetString();
                if (!string.IsNullOrWhiteSpace(d))
                {
                    if (string.IsNullOrWhiteSpace(message) ||
                        message.Equals("An unexpected error occurred.", StringComparison.OrdinalIgnoreCase))
                        message = d;
                    else if (!message.Contains(d, StringComparison.OrdinalIgnoreCase))
                        message = $"{message} — {d}";
                }
            }
        }
        catch { /* raw */ }
        if (response.StatusCode == System.Net.HttpStatusCode.Forbidden &&
            (string.IsNullOrWhiteSpace(message) || message == body || message.StartsWith("{")))
            message = "Forbidden — your account cannot save these settings.";
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            var path = response.RequestMessage?.RequestUri?.AbsolutePath ?? "";
            if (path.Contains("/api/pricing", StringComparison.OrdinalIgnoreCase) ||
                path.Contains("/api/catalogue", StringComparison.OrdinalIgnoreCase) ||
                path.Contains("/api/bookings", StringComparison.OrdinalIgnoreCase) ||
                path.Contains("/api/roles", StringComparison.OrdinalIgnoreCase) ||
                path.Contains("/api/users", StringComparison.OrdinalIgnoreCase) ||
                path.Contains("/api/system", StringComparison.OrdinalIgnoreCase))
            {
                message =
                    "Server outdated — missing " + path
                    + ". Force-update server: git fetch origin && git reset --hard origin/main && ./scripts/restart-workshopos.sh --update, then reconnect. "
                    + message;
            }
            else if (string.IsNullOrWhiteSpace(body) || message.Contains("Not Found", StringComparison.OrdinalIgnoreCase))
            {
                message = "404 Not Found";
            }
        }
        throw new InvalidOperationException(message);
    }
}
