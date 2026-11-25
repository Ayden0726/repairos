using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class SetupPage : Page
{
    public SetupViewModel ViewModel { get; }

    public SetupPage()
    {
        ViewModel = App.Services.GetRequiredService<SetupViewModel>();
        InitializeComponent();
        DataContext = ViewModel;
        ViewModel.OnCompleted = () => Frame.Navigate(typeof(LoginPage));
        Loaded += (_, _) =>
        {
            ViewModel.IsHomeWorkshop = true;
            ViewModel.ShowBeginnerTips = false;
            SyncThemeToggle();
        };
    }

    private void OwnerPassword_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox box)
            ViewModel.OwnerPassword = box.Password;
    }

    private void OwnerPin_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox box)
            ViewModel.OwnerPin = box.Password;
    }

    private void WorkshopStyleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (WorkshopStyleCombo.SelectedItem is ComboBoxItem item && item.Tag is string tag)
            ViewModel.IsHomeWorkshop = string.Equals(tag, "Home", StringComparison.OrdinalIgnoreCase);
    }

    private void ThemeLight_Click(object sender, RoutedEventArgs e)
    {
        ThemeService.SetLightOrDark(false);
        SyncThemeToggle();
    }

    private void ThemeDark_Click(object sender, RoutedEventArgs e)
    {
        ThemeService.SetLightOrDark(true);
        SyncThemeToggle();
    }

    private void SyncThemeToggle()
    {
        var dark = ThemeService.IsDarkPreference(App.Services.GetRequiredService<IAppSettingsStore>().Theme);
        ThemeDarkBtn.Style = dark ? (Style)Application.Current.Resources["AccentButtonStyle"] : null;
        ThemeLightBtn.Style = dark ? null : (Style)Application.Current.Resources["AccentButtonStyle"];
    }
}
