using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class SetupPage : Page
{
    public SetupViewModel ViewModel { get; }

    public SetupPage()
    {
        ViewModel = App.Services.GetRequiredService<SetupViewModel>();
        InitializeComponent();
    }

    private void Password_PasswordChanged(object sender, RoutedEventArgs e) => ViewModel.Password = PasswordBox.Password;
    private void Confirm_PasswordChanged(object sender, RoutedEventArgs e) => ViewModel.ConfirmPassword = ConfirmBox.Password;
    private void Pin_PasswordChanged(object sender, RoutedEventArgs e) => ViewModel.Pin = PinBox.Password;
    private void PinConfirm_PasswordChanged(object sender, RoutedEventArgs e) => ViewModel.PinConfirm = PinConfirmBox.Password;
}
