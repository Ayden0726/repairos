using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class ServerConnectPage : Page
{
    public ServerConnectViewModel ViewModel { get; }
    public ServerConnectPage()
    {
        ViewModel = App.Services.GetRequiredService<ServerConnectViewModel>();
        InitializeComponent();
    }
}
