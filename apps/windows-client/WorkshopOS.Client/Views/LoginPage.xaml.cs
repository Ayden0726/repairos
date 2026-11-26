using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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
    }

    private void Password_PasswordChanged(object sender, RoutedEventArgs e) => ViewModel.Password = PasswordBox.Password;
    private void Pin_PasswordChanged(object sender, RoutedEventArgs e) => ViewModel.Pin = PinBox.Password;

    private void Staff_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is StaffPickItem item)
            ViewModel.SelectStaff(item);
    }
}
