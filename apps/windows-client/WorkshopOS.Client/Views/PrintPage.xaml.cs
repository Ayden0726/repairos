using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class PrintPage : Page
{
    public PrintCenterViewModel ViewModel { get; }

    public PrintPage()
    {
        ViewModel = App.Services.GetRequiredService<PrintCenterViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private async void Retry_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PrintQueueItemDto item })
            await ViewModel.RetryCommand.ExecuteAsync(item);
    }

    private async void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PrintQueueItemDto item })
            await ViewModel.CancelCommand.ExecuteAsync(item);
    }
}
