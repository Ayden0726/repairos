using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class JobDetailPage : Page
{
    public JobDetailViewModel ViewModel { get; }

    public JobDetailPage()
    {
        ViewModel = App.Services.GetRequiredService<JobDetailViewModel>();
        InitializeComponent();
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.JobId = e.Parameter?.ToString() ?? "";
        await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private async void CheckPass_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id }) await ViewModel.SetCheckAsync(id, "pass");
    }
    private async void CheckFail_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id }) await ViewModel.SetCheckAsync(id, "fail");
    }
    private async void CheckNa_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id }) await ViewModel.SetCheckAsync(id, "na");
    }

    private async void AdvanceStatus_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string status })
            await ViewModel.AdvanceStatusCommand.ExecuteAsync(status);
    }

    private async void LabourChoice_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Models.LabourChoiceDto choice })
            await ViewModel.ChooseLabourCommand.ExecuteAsync(choice);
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
}
