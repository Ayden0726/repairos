using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.Views;

namespace WorkshopOS.Client.ViewModels;

public partial class ProfileViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly AuthSession _session;
    private readonly IThemeService _theme;

    public ProfileViewModel(ApiClient api, AuthSession session, IAppSettingsStore settings, IThemeService theme)
    {
        _api = api;
        _session = session;
        _theme = theme;
        ThemeIndex = ThemeService.Parse(settings.ThemeMode) switch
        {
            AppThemeMode.Light => 1,
            AppThemeMode.Dark => 2,
            _ => 0
        };
        ApplyUser(_session.User);
    }

    [ObservableProperty] private string displayName = "";
    [ObservableProperty] private string usernameOrEmail = "";
    [ObservableProperty] private string roleLabel = "";
    [ObservableProperty] private string pinStatus = "Loading PIN status…";
    [ObservableProperty] private string currentPassword = "";
    [ObservableProperty] private string newPassword = "";
    [ObservableProperty] private string confirmPassword = "";
    [ObservableProperty] private string pinCurrentPassword = "";
    [ObservableProperty] private string newPin = "";
    [ObservableProperty] private string confirmPin = "";
    [ObservableProperty] private int themeIndex;
    [ObservableProperty] private string? info;
    [ObservableProperty] private string? error;
    [ObservableProperty] private bool busy;

    public event Action? LockWorkstationRequested;
    public event Action? CredentialsCleared;

    partial void OnThemeIndexChanged(int value)
    {
        var mode = value switch
        {
            1 => AppThemeMode.Light,
            2 => AppThemeMode.Dark,
            _ => AppThemeMode.System
        };
        _theme.Apply(mode);
        Info = mode switch
        {
            AppThemeMode.Light => "Light mode saved on this PC.",
            AppThemeMode.Dark => "Dark mode saved on this PC.",
            _ => "Matching Windows theme on this PC."
        };
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        Error = null;
        try
        {
            var me = await _api.MeAsync();
            ApplyUser(me);
            await LoadPinStatusAsync();
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            ApplyUser(_session.User);
        }
    }

    [RelayCommand]
    private async Task ChangePasswordAsync()
    {
        if (Busy) return;
        Busy = true;
        Info = null;
        Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(CurrentPassword))
                throw new InvalidOperationException("Enter your current password.");
            if (NewPassword.Length < 10)
                throw new InvalidOperationException("Use at least 10 characters for the new password.");
            if (NewPassword != ConfirmPassword)
                throw new InvalidOperationException("New password and confirmation do not match.");

            await _api.ChangeMyPasswordAsync(CurrentPassword, NewPassword, ConfirmPassword);
            CurrentPassword = "";
            NewPassword = "";
            ConfirmPassword = "";
            CredentialsCleared?.Invoke();
            Info = "Password updated.";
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

    [RelayCommand]
    private async Task ChangePinAsync()
    {
        if (Busy) return;
        Busy = true;
        Info = null;
        Error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(PinCurrentPassword))
                throw new InvalidOperationException("Enter your current password to change your PIN.");
            var digits = new string((NewPin ?? "").Where(char.IsDigit).ToArray());
            if (digits.Length is < 4 or > 6)
                throw new InvalidOperationException("PIN must be 4–6 digits.");
            if (NewPin != ConfirmPin)
                throw new InvalidOperationException("PIN and confirmation do not match.");

            await _api.SetMyPinAsync(digits, PinCurrentPassword);
            if (_session.User is not null) _session.User.HasPin = true;
            PinCurrentPassword = "";
            NewPin = "";
            ConfirmPin = "";
            CredentialsCleared?.Invoke();
            Info = "PIN updated. You can use it on the lock screen and sign-in.";
            await LoadPinStatusAsync();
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

    [RelayCommand]
    private void LockWorkstation() => LockWorkstationRequested?.Invoke();

    [RelayCommand]
    private async Task SwitchEmployeeAsync()
    {
        if (Busy) return;
        Busy = true;
        Info = null;
        Error = null;
        try
        {
            await _api.LogoutAsync();
            if (App.MainWindowInstance is MainWindow w)
                w.AppRootFrame.Navigate(typeof(LoginPage));
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            Busy = false;
        }
    }

    private async Task LoadPinStatusAsync()
    {
        try
        {
            var status = await _api.GetMyPinAsync();
            PinStatus = status.HasPin
                ? "A PIN is set for counter unlock and quick sign-in."
                : "No PIN yet. Set one below for shared counter PCs.";
            if (_session.User is not null) _session.User.HasPin = status.HasPin;
        }
        catch
        {
            PinStatus = _session.User?.HasPin == true
                ? "A PIN is set for counter unlock and quick sign-in."
                : "PIN status unavailable.";
        }
    }

    private void ApplyUser(Models.UserDto? user)
    {
        if (user is null)
        {
            DisplayName = "Not signed in";
            UsernameOrEmail = "";
            RoleLabel = "";
            return;
        }

        DisplayName = string.IsNullOrWhiteSpace(user.Name) ? "Staff" : user.Name.Trim();
        var username = string.IsNullOrWhiteSpace(user.Username) ? null : user.Username.Trim();
        var email = string.IsNullOrWhiteSpace(user.Email) ? null : user.Email.Trim();
        UsernameOrEmail = username is not null && email is not null &&
                          !string.Equals(username, email, StringComparison.OrdinalIgnoreCase)
            ? $"{username} · {email}"
            : username ?? email ?? "";
        RoleLabel = string.IsNullOrWhiteSpace(user.Role) ? "" : FormatRole(user.Role);
    }

    private static string FormatRole(string role) =>
        role.ToLowerInvariant() switch
        {
            "owner" => "Owner",
            "admin" => "Admin",
            "manager" => "Manager",
            "counter" => "Counter",
            "technician" => "Technician",
            "inventory" => "Inventory",
            "accounts" => "Accounts",
            "trainee" => "Trainee",
            _ => char.ToUpperInvariant(role[0]) + role[1..]
        };
}
