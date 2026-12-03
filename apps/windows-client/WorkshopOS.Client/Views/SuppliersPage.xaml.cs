using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class SuppliersPage : Page
{
    public SuppliersViewModel ViewModel { get; }

    public SuppliersPage()
    {
        ViewModel = App.Services.GetRequiredService<SuppliersViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private void OpenPartsEta_Click(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(PartsEtaPage));

    private async void ReceivePo_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: SupplierBoardOrderDto order })
            await ViewModel.ReceivePoCommand.ExecuteAsync(order);
    }

    private void OpenJob_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: SupplierBoardOrderDto { JobId: { Length: > 0 } jobId } })
            Frame?.Navigate(typeof(JobDetailPage), jobId);
    }
}
