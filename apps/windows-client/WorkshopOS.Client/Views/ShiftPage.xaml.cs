using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class ShiftPage : Page
{
    public ShiftViewModel ViewModel { get; }

    public ShiftPage()
    {
        ViewModel = App.Services.GetRequiredService<ShiftViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadOpenCommand.ExecuteAsync(null);
    }

    private async void Ack_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
            await ViewModel.AckHandoffAsync(id);
    }
}
