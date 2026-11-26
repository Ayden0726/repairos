using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class ServerConnectPage : Page
{
    public ServerConnectViewModel ViewModel { get; }

    public ServerConnectPage()
    {
        ViewModel = App.Services.GetRequiredService<ServerConnectViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.BootstrapAsync();
    }

    private async void FoundServer_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is string label)
            await ViewModel.ConnectToFoundAsync(label);
    }

    private async void RecentServer_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is string url)
            await ViewModel.ConnectToRecentAsync(url);
    }

    private async void ServerUrl_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter && ViewModel.ConnectCommand.CanExecute(null))
            await ViewModel.ConnectCommand.ExecuteAsync(null);
    }
}
