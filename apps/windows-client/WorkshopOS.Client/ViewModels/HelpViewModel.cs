using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.Services;
using Visibility = Microsoft.UI.Xaml.Visibility;

namespace WorkshopOS.Client.ViewModels;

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
