using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class AccountSetupPage : Page
{
    public AccountSetupViewModel ViewModel { get; }

    public AccountSetupPage()
    {
        ViewModel = App.Services.GetRequiredService<AccountSetupViewModel>();
        InitializeComponent();
    }

    private void NewPassword_PasswordChanged(object sender, RoutedEventArgs e) =>
        ViewModel.NewPassword = NewPasswordBox.Password;

    private void ConfirmPassword_PasswordChanged(object sender, RoutedEventArgs e) =>
        ViewModel.ConfirmPassword = ConfirmPasswordBox.Password;

    private void NewPin_PasswordChanged(object sender, RoutedEventArgs e) =>
        ViewModel.NewPin = NewPinBox.Password;

    private void ConfirmPin_PasswordChanged(object sender, RoutedEventArgs e) =>
        ViewModel.ConfirmPin = ConfirmPinBox.Password;
}
