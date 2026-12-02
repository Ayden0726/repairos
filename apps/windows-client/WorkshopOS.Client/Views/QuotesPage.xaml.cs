using Microsoft.UI.Xaml;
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
        Loaded += async (_, _) =>
        {
            await ViewModel.LoadCatalogCommand.ExecuteAsync(null);
            await ViewModel.LoadCommand.ExecuteAsync(null);
        };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is string hint)
        {
            if (hint == "quick") ViewModel.ShowQuickQuote();
            else if (hint == "new") ViewModel.ShowNewQuote();
        }
    }

    private void Brand_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.RefreshModelsForBrand();

    private async void FilterBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FilterBox.SelectedItem is ComboBoxItem item)
            ViewModel.StatusFilter = item.Tag?.ToString() ?? "active";
        if (ViewModel.LoadCommand.CanExecute(null))
            await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e) =>
        ViewModel.ApplySearchFilter();

    private void ShowQuick_Click(object sender, RoutedEventArgs e) => ViewModel.ShowQuickQuote();

    private void ShowNew_Click(object sender, RoutedEventArgs e) => ViewModel.ShowNewQuote();

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string jobId })
            Frame?.Navigate(typeof(JobDetailPage), jobId);
    }

    private async void Print_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string jobId })
            await ViewModel.PrintQuoteAsync(jobId);
    }

    private async void Alt_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ListView { SelectedItem: QuickQuoteAltDto alt })
            await ViewModel.SelectAlternativeAsync(alt);
    }
}
