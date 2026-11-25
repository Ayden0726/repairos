using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class ServerConnectPage : Page
{
    public ServerConnectViewModel ViewModel { get; }

    public ServerConnectPage()
    {
        ViewModel = App.Services.GetRequiredService<ServerConnectViewModel>();
        InitializeComponent();
        DataContext = ViewModel;
        BrandTitleText.Text = ClientBrand.AppName;
        ClientVersionBanner.Text = ClientAppInfo.BannerText;
        ViewModel.Navigate = route => Frame.Navigate(route == "setup" ? typeof(SetupPage) : typeof(LoginPage));
        ViewModel.FoundServersChanged = RefreshFoundServersUi;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        BrandTitleText.Text = ClientBrand.AppName;
        SyncThemeToggle();

        var settings = App.Services.GetRequiredService<IAppSettingsStore>();
        var hasSaved = !string.IsNullOrWhiteSpace(settings.ServerUrl);
        ReconnectBtn.Visibility = hasSaved ? Visibility.Visible : Visibility.Collapsed;
        if (hasSaved)
            ReconnectBtn.Content = $"Reconnect to {settings.ServerUrl}";

        // Quiet background scan so "only one server" can one-tap connect.
        await ViewModel.QuietScanAsync();
        RefreshFoundServersUi();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is string message && !string.IsNullOrWhiteSpace(message))
            ViewModel.Error = message;
    }

    private void RefreshFoundServersUi()
    {
        AutoConnectSingleBtn.Visibility = ViewModel.FoundServers.Count == 1
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (ViewModel.FoundServers.Count == 1)
            AutoConnectSingleBtn.Content = $"Connect to {ViewModel.FoundServers[0]}";
    }

    private void Reconnect_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.ConnectCommand.CanExecute(null))
            ViewModel.ConnectCommand.Execute(null);
    }

    private void AutoConnectSingle_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.FoundServers.Count != 1) return;
        ViewModel.ServerUrl = ViewModel.FoundServers[0];
        if (ViewModel.ConnectCommand.CanExecute(null))
            ViewModel.ConnectCommand.Execute(null);
    }

    private void FoundServer_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is string url)
        {
            ViewModel.ServerUrl = url;
            ViewModel.ConnectCommand.Execute(null);
        }
    }

    private void ClearSaved_Click(object sender, RoutedEventArgs e)
    {
        var settings = App.Services.GetRequiredService<IAppSettingsStore>();
        settings.ClearConnection();
        ViewModel.ServerUrl = "http://127.0.0.1:5088";
        ViewModel.PairingCode = string.Empty;
        ViewModel.Error = null;
        ViewModel.StatusText = "Cleared all saved server data. Enter a pairing code or URL.";
        ReconnectBtn.Visibility = Visibility.Collapsed;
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
