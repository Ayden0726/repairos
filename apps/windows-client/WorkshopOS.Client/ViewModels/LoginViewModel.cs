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

