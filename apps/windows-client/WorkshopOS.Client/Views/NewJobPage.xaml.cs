using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.Storage.Pickers;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class NewJobPage : Page
{
    public NewJobViewModel ViewModel { get; }

    public NewJobPage()
    {
        ViewModel = App.Services.GetRequiredService<NewJobViewModel>();
        InitializeComponent();
        ViewModel.Created = id => Frame?.Navigate(typeof(JobDetailPage), id);
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await ViewModel.LoadCatalogCommand.ExecuteAsync(null);
        await ViewModel.LoadFaultChipsCommand.ExecuteAsync(null);
    }

    private void Brand_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.RefreshModelsForBrand();

    private void Model_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox box && box.SelectedItem is string model)
            ViewModel.SelectedModel = model;
    }

    private async void AddPhoto_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string kind }) return;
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
        ViewModel.SetPhotoPath(kind, file.Path);
    }

    private void MarkAllOk_Click(object sender, RoutedEventArgs e) => ViewModel.MarkAllTestsOk();
    private void ClearTests_Click(object sender, RoutedEventArgs e) => ViewModel.ClearTests();

    private void FaultChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Content: string chip })
            ViewModel.ApplyFaultChip(chip);
    }

    private void ExpressLane_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
        {
            var lane = ViewModel.ExpressLanes.FirstOrDefault(l => l.Id == id);
            if (lane is not null) ViewModel.ApplyExpressLane(lane);
        }
    }

    private async void Promise_LostFocus(object sender, RoutedEventArgs e) =>
        await ViewModel.CheckPromiseCommand.ExecuteAsync(null);

    private void Promise_DateChanged(CalendarDatePicker sender, CalendarDatePickerDateChangedEventArgs args) =>
        ViewModel.SetPromisedDate(args.NewDate);

    private async void Customer_LostFocus(object sender, RoutedEventArgs e) =>
        await ViewModel.SearchCustomersCommand.ExecuteAsync(null);

    private void CustomerMatch_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is CustomerDto customer)
            ViewModel.UseCustomer(customer);
    }

    private void ClearCustomer_Click(object sender, RoutedEventArgs e) =>
        ViewModel.ClearCustomerLink();
}
