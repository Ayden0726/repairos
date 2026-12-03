using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class PartsEtaPage : Page
{
    public PartsEtaViewModel ViewModel { get; }

    public PartsEtaPage()
    {
        ViewModel = App.Services.GetRequiredService<PartsEtaViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private void Order_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is PartsEtaOrderDto { JobId: { Length: > 0 } jobId })
            Frame?.Navigate(typeof(JobDetailPage), jobId);
    }

    private void Job_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is PartsEtaJobDto row)
            Frame?.Navigate(typeof(JobDetailPage), row.Id);
    }

    private async void ReceivePo_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: SupplierBoardOrderDto order })
            await ViewModel.ReceivePoCommand.ExecuteAsync(order);
    }

    private async void BatchLabels_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: SupplierBoardOrderDto order })
            await ViewModel.BatchLabelsCommand.ExecuteAsync(order);
    }

    private void OpenSuppliers_Click(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(SuppliersPage));
}
