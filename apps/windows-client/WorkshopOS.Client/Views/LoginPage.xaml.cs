using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class LoginPage : Page
{
    public LoginViewModel ViewModel { get; }

    public LoginPage()
    {
        ViewModel = App.Services.GetRequiredService<LoginViewModel>();
        InitializeComponent();
        Loaded += OnLoaded;
        ViewModel.MfaCodeFocusRequested += () => MfaCodeBox?.Focus(FocusState.Programmatic);
        ViewModel.PinFocusRequested += OnPinFocusRequested;
    }

    private void OnPinFocusRequested()
    {
        try
        {
            if (PinBox is null) return;
            PinBox.Password = "";
            PinBox.Focus(FocusState.Programmatic);
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "LoginPage.OnPinFocusRequested");
        }
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel.LoadStaffAsync();
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "LoginPage.LoadStaffAsync");
            ViewModel.StaffHint = ex.Message;
        }
    }

    private async void MfaCode_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter) return;
        e.Handled = true;
        if (ViewModel.Busy) return;
        if (ViewModel.MfaVerifyCommand.CanExecute(null))
            await ViewModel.MfaVerifyCommand.ExecuteAsync(null);
    }

    private void Password_PasswordChanged(object sender, RoutedEventArgs e) => ViewModel.Password = PasswordBox.Password;

    private void Pin_PasswordChanged(object sender, RoutedEventArgs e)
    {
        ViewModel.Pin = PinBox.Password;
        // Auto-submit after 6 digits is optional and off by default (Settings / client preference).
        // Busy + CanExecute prevent duplicate login requests while a PIN attempt is in flight.
        if (ViewModel.AutoSubmitPinAfterSix
            && !ViewModel.Busy
            && PinBox.Password.Length >= 6
            && ViewModel.PinLoginCommand.CanExecute(null))
        {
            _ = ViewModel.PinLoginCommand.ExecuteAsync(null);
        }
    }

    private void StaffButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (sender is not Button { Tag: StaffPickItem item }) return;
            ViewModel.SelectStaff(item);
            // SelectStaff raises PinFocusRequested when HasPin (clears + focuses PinBox).
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "LoginPage.StaffButton_Click");
            ViewModel.Error = ex.Message;
        }
    }

    private async void Credential_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter) return;
        e.Handled = true;
        if (ViewModel.Busy) return;
        if (ViewModel.UsePinMode)
        {
            if (ViewModel.PinLoginCommand.CanExecute(null))
                await ViewModel.PinLoginCommand.ExecuteAsync(null);
        }
        else if (ViewModel.LoginCommand.CanExecute(null))
        {
            await ViewModel.LoginCommand.ExecuteAsync(null);
        }
    }
}
