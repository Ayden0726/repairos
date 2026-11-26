using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class ShellPage : Page
{
    public ShellViewModel ViewModel { get; }

    public ShellPage()
    {
        ViewModel = App.Services.GetRequiredService<ShellViewModel>();
        InitializeComponent();
        Loaded += (_, _) => ContentFrame.Navigate(typeof(JobsPage));
    }

    public void OpenJob(string id) => ContentFrame.Navigate(typeof(JobDetailPage), id);


    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.IsSettingsSelected)
        {
            ContentFrame.Navigate(typeof(SettingsPage));
            return;
        }
        var tag = (args.SelectedItem as NavigationViewItem)?.Tag as string;
        NavigateTag(tag);
    }

    private void NavigateTag(string? tag)
    {
        switch (tag)
        {
            case "new": ContentFrame.Navigate(typeof(NewJobPage)); break;
            case "jobs": ContentFrame.Navigate(typeof(JobsPage)); break;
            case "customers": ContentFrame.Navigate(typeof(CustomersPage)); break;
            case "inventory": ContentFrame.Navigate(typeof(InventoryPage)); break;
            case "pos": ContentFrame.Navigate(typeof(PosPage)); break;
        }
    }

    private void Search_Click(object sender, RoutedEventArgs e) => OpenSearch();
    private void Search_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter) OpenSearch();
    }

    private void OpenSearch()
    {
        var q = ViewModel.SearchQuery.Trim();
        if (string.IsNullOrWhiteSpace(q)) return;
        OpenJob(q);
    }
}
