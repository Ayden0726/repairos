using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class ServerConnectPage : Page
{
    public ServerConnectViewModel ViewModel { get; }

    public ServerConnectPage()
    {
        ViewModel = App.Services.GetRequiredService<ServerConnectViewModel>();
        // Required for {Binding} on TextBoxes/TextBlocks (avoids x:Bind Connect cast crashes).
        DataContext = ViewModel;
        InitializeComponent();
        // Enter submits even when TextBox marks the key handled.
        AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(Page_KeyDown), handledEventsToo: true);
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel.BootstrapAsync();
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "ServerConnectPage.BootstrapAsync");
            ViewModel.Error = ex.Message;
            ViewModel.StatusText = "Ready when you are.";
            ViewModel.Busy = false;
        }
    }

    private async void Page_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        try
        {
            if (ViewModel.AdvancedVisibility == Visibility.Visible
                && ViewModel.ConnectCommand.CanExecute(null))
            {
                e.Handled = true;
                await ViewModel.ConnectCommand.ExecuteAsync(null);
                return;
            }

            if (!string.IsNullOrWhiteSpace(ViewModel.PairingCode)
                && ViewModel.PairWithCodeCommand.CanExecute(null))
            {
                e.Handled = true;
                await ViewModel.PairWithCodeCommand.ExecuteAsync(null);
            }
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "ServerConnectPage.Page_KeyDown");
            ViewModel.Error = ex.Message;
        }
    }

    private async void FoundServerButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (sender is Button { Tag: ServerEntry entry })
                await ViewModel.ConnectToFoundAsync(entry);
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "ServerConnectPage.FoundServerButton_Click");
            ViewModel.Error = ex.Message;
        }
    }

    private async void RecentServerButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (sender is Button { Tag: ServerEntry entry })
                await ViewModel.ConnectToRecentAsync(entry.Url);
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "ServerConnectPage.RecentServerButton_Click");
            ViewModel.Error = ex.Message;
        }
    }
}
