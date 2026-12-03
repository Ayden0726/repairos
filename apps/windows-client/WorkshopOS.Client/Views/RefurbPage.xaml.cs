using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class RefurbPage : Page
{
    public RefurbViewModel ViewModel { get; }

    public RefurbPage()
    {
        ViewModel = App.Services.GetRequiredService<RefurbViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private async void OpenUnit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
            await ViewModel.SelectUnitAsync(id);
    }
}
