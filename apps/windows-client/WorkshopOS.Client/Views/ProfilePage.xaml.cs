using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class ProfilePage : Page
{
    public ProfileViewModel ViewModel { get; }

    public ProfilePage()
    {
        ViewModel = App.Services.GetRequiredService<ProfileViewModel>();
        InitializeComponent();
        ViewModel.LockWorkstationRequested += OnLockWorkstationRequested;
        ViewModel.CredentialsCleared += ClearPasswordBoxes;
        Unloaded += (_, _) =>
        {
            ViewModel.LockWorkstationRequested -= OnLockWorkstationRequested;
            ViewModel.CredentialsCleared -= ClearPasswordBoxes;
        };
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ClearPasswordBoxes();
        await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private void CurrentPassword_PasswordChanged(object sender, RoutedEventArgs e) =>
        ViewModel.CurrentPassword = CurrentPasswordBox.Password;

    private void NewPassword_PasswordChanged(object sender, RoutedEventArgs e) =>
        ViewModel.NewPassword = NewPasswordBox.Password;

    private void ConfirmPassword_PasswordChanged(object sender, RoutedEventArgs e) =>
        ViewModel.ConfirmPassword = ConfirmPasswordBox.Password;

    private void PinCurrentPassword_PasswordChanged(object sender, RoutedEventArgs e) =>
        ViewModel.PinCurrentPassword = PinCurrentPasswordBox.Password;

    private void NewPin_PasswordChanged(object sender, RoutedEventArgs e) =>
        ViewModel.NewPin = NewPinBox.Password;

    private void ConfirmPin_PasswordChanged(object sender, RoutedEventArgs e) =>
        ViewModel.ConfirmPin = ConfirmPinBox.Password;

    private void OnLockWorkstationRequested()
    {
        FindShell()?.ShowLockOverlay();
    }

    private void ClearPasswordBoxes()
    {
        CurrentPasswordBox.Password = "";
        NewPasswordBox.Password = "";
        ConfirmPasswordBox.Password = "";
        PinCurrentPasswordBox.Password = "";
        NewPinBox.Password = "";
        ConfirmPinBox.Password = "";
        ViewModel.CurrentPassword = "";
        ViewModel.NewPassword = "";
        ViewModel.ConfirmPassword = "";
        ViewModel.PinCurrentPassword = "";
        ViewModel.NewPin = "";
        ViewModel.ConfirmPin = "";
    }

    private ShellPage? FindShell()
    {
        DependencyObject? current = this;
        while (current is not null)
        {
            if (current is ShellPage shell) return shell;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }
}
