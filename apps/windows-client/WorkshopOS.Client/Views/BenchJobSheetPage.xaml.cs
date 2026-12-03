using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.Storage.Pickers;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class BenchJobSheetPage : Page
{
    public JobDetailViewModel ViewModel { get; }

    public BenchJobSheetPage()
    {
        ViewModel = App.Services.GetRequiredService<JobDetailViewModel>();
        InitializeComponent();
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        var jobId = e.Parameter?.ToString() ?? "";
        ViewModel.JobId = jobId;
        var session = App.Services.GetRequiredService<AuthSession>();
        if (!JobNavigation.CanOpenBenchSheet(session.User?.Role))
        {
            Frame?.Navigate(typeof(JobDetailPage), jobId);
            return;
        }
        await ViewModel.LoadCommand.ExecuteAsync(null);
        var shell = ShellPage.FindInTree(this);
        var number = ViewModel.Bundle?.Job.Number;
        var title = string.IsNullOrWhiteSpace(number)
            ? $"Bench · {ViewModel.CustomerName}"
            : $"Bench · {number}";
        if (shell is not null && !string.IsNullOrWhiteSpace(jobId))
            shell.RegisterOpenRecord(ShellOpenRecordKind.Job, jobId, title);
        shell?.ViewModel.SetBreadcrumbForPage(typeof(BenchJobSheetPage), jobId);
    }

    private void FullTicket_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(ViewModel.JobId))
            Frame?.Navigate(typeof(JobDetailPage), ViewModel.JobId);
    }

    private async void AttachPhoto_Click(object sender, RoutedEventArgs e) =>
        await PickAndUploadAsync("intake");

    private async void AttachHandoverPhoto_Click(object sender, RoutedEventArgs e) =>
        await PickAndUploadAsync("handover");

    private async Task PickAndUploadAsync(string kind)
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(".jpg");
        picker.FileTypeFilter.Add(".jpeg");
        picker.FileTypeFilter.Add(".png");
        picker.FileTypeFilter.Add(".webp");
        var window = App.MainWindowInstance;
        if (window is not null)
        {
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
        }
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        await ViewModel.UploadPhotoFromPathAsync(file.Path, kind);
    }

    private async void CheckBox_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { Tag: string id }) await ViewModel.ToggleCheckAsync(id, true);
    }

    private async void CheckBox_Unchecked(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { Tag: string id }) await ViewModel.ToggleCheckAsync(id, false);
    }
}