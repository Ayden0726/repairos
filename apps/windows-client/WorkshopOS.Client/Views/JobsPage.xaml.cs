using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class JobsPage : Page
{
    public JobsViewModel ViewModel { get; }

    public JobsPage()
    {
        ViewModel = App.Services.GetRequiredService<JobsViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private async void FilterBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FilterBox.SelectedItem is ComboBoxItem item)
            ViewModel.Filter = item.Tag?.ToString() ?? "";
        if (ViewModel.LoadCommand.CanExecute(null))
            await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private void Jobs_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not JobRowDto job) return;
        Frame?.Navigate(typeof(JobDetailPage), job.Id);
    }
}
