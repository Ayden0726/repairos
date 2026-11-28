using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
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
        await ViewModel.LoadFaultChipsCommand.ExecuteAsync(null);
    }

    private void FaultChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Content: string chip })
            ViewModel.ApplyFaultChip(chip);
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
