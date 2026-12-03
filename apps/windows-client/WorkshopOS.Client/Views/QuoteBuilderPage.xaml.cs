using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class QuoteBuilderPage : Page
{
    public QuoteBuilderViewModel ViewModel { get; }

    public QuoteBuilderPage()
    {
        ViewModel = App.Services.GetRequiredService<QuoteBuilderViewModel>();
        InitializeComponent();
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.JobId = e.Parameter?.ToString() ?? "";
        await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (Frame?.CanGoBack == true)
            Frame.GoBack();
        else
            Frame?.Navigate(typeof(QuotesPage));
    }

    private void OpenFullTicket_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(ViewModel.JobId))
            Frame?.Navigate(typeof(JobDetailPage), ViewModel.JobId);
    }

    private async void LabourChoice_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Models.LabourChoiceDto choice })
            await ViewModel.ChooseLabourCommand.ExecuteAsync(choice);
    }

    private async void PartSearchAdd_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Models.InventoryPartDto part })
            await ViewModel.AttachSearchedPartCommand.ExecuteAsync(part);
    }

    private async void QuoteRemove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Models.QuoteLineDto line })
            await ViewModel.RemoveQuoteLineCommand.ExecuteAsync(line);
    }

    private async void QuoteQty_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Models.QuoteLineDto line })
            await ViewModel.BumpQuoteQtyCommand.ExecuteAsync(line);
    }

    private async void QuoteOptionSelect_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Models.QuoteOptionDto option })
            await ViewModel.SelectQuoteOptionAsync(option);
    }
}
