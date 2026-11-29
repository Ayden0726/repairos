using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class QuotesPage : Page
{
    public QuotesViewModel ViewModel { get; }

    public QuotesPage()
    {
        ViewModel = App.Services.GetRequiredService<QuotesViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is string hint && hint == "new")
            ViewModel.Info = "Fill in the soft quote form above — it stays off the floor board until you convert it.";
    }

    private async void FilterBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FilterBox.SelectedItem is ComboBoxItem item)
            ViewModel.StatusFilter = item.Tag?.ToString() ?? "active";
        if (ViewModel.LoadCommand.CanExecute(null))
            await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private void Quotes_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not QuoteDeckItemDto row) return;
        Frame?.Navigate(typeof(JobDetailPage), row.JobId);
    }
}
