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
}
