using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class BoardPage : Page
{
    public BoardViewModel ViewModel { get; }

    public BoardPage()
    {
        ViewModel = App.Services.GetRequiredService<BoardViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private async void Revoke_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: BoardDisplayDto display })
            await ViewModel.RevokeCommand.ExecuteAsync(display);
    }
}
