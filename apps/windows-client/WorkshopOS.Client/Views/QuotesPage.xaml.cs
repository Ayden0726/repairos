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
        ViewModel.PropertyChanged += async (_, e) =>
        {
            if (e.PropertyName == nameof(QuotesViewModel.LastCreatedJobId)
                && !string.IsNullOrWhiteSpace(ViewModel.LastCreatedJobId))
            {
                var id = ViewModel.LastCreatedJobId;
                ViewModel.LastCreatedJobId = null;
                OpenBuilder(id!);
            }
            await Task.CompletedTask;
        };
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
            else ViewModel.ShowDashboard();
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

    private async void StatFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string filter })
        {
            ViewModel.ShowDashboard();
            await ViewModel.ApplyStatusFilterAsync(filter);
            foreach (var item in FilterBox.Items.OfType<ComboBoxItem>())
            {
                if ((item.Tag?.ToString() ?? "") == filter)
                {
                    FilterBox.SelectedItem = item;
                    break;
                }
            }
        }
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e) =>
        ViewModel.ApplySearchFilter();

    private void ShowQuick_Click(object sender, RoutedEventArgs e) => ViewModel.ShowQuickQuote();

    private void ShowNew_Click(object sender, RoutedEventArgs e) => ViewModel.ShowNewQuote();

    private void ShowDesk_Click(object sender, RoutedEventArgs e) => ViewModel.ShowDashboard();

    private void OpenBuilder(string jobId) =>
        Frame?.Navigate(typeof(QuoteBuilderPage), jobId);

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string jobId })
            OpenBuilder(jobId);
    }

    private void OpenTicket_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string jobId })
            Frame?.Navigate(typeof(JobDetailPage), jobId);
    }

    private void Quote_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is QuoteDeckItemDto row)
            OpenBuilder(row.JobId);
    }

    private void More_Click(object sender, RoutedEventArgs e) { /* flyout opens from Button.Flyout */ }

    private async void Print_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string jobId })
            await ViewModel.PrintQuoteAsync(jobId);
    }

    private async void Sms_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string jobId })
            await ViewModel.SendQuoteSmsAsync(jobId);
    }

    private async void Email_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string jobId })
            await ViewModel.SendQuoteEmailAsync(jobId);
    }

    private async void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string jobId })
            await ViewModel.DuplicateQuoteAsync(jobId);
    }

    private async void Archive_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string jobId })
            await ViewModel.ArchiveQuoteAsync(jobId);
    }

    private async void Issue_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string jobId })
            await ViewModel.IssueQuoteAsync(jobId);
    }

    private async void Alt_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ListView { SelectedItem: QuickQuoteAltDto alt })
            await ViewModel.SelectAlternativeAsync(alt);
    }
}
