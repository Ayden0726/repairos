using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class LoginPage : Page
{
    public LoginViewModel ViewModel { get; }

    public LoginPage()
    {
        ViewModel = App.Services.GetRequiredService<LoginViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadStaffAsync();
        ViewModel.MfaCodeFocusRequested += () => MfaCodeBox?.Focus(FocusState.Programmatic);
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
        if (ViewModel.AutoSubmitPinAfterSix
            && !ViewModel.Busy
            && PinBox.Password.Length >= 6
            && ViewModel.PinLoginCommand.CanExecute(null))
        {
            _ = ViewModel.PinLoginCommand.ExecuteAsync(null);
        }
    }

    private void Staff_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is StaffPickItem item)
        {
            ViewModel.SelectStaff(item);
            if (item.HasPin)
            {
                PinBox.Password = "";
                ViewModel.Pin = "";
                PinBox.Focus(FocusState.Programmatic);
            }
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
