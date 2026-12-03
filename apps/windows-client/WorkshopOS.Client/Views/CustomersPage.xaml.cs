using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class CustomersPage : Page
{
    public CustomersViewModel ViewModel { get; }

    public CustomersPage()
    {
        ViewModel = App.Services.GetRequiredService<CustomersViewModel>();
        InitializeComponent();
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is string phone && !string.IsNullOrWhiteSpace(phone))
            ViewModel.Query = phone;
        await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private async void Customer_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is CustomerDto customer)
        {
            await ViewModel.SelectCustomerAsync(customer.Id);
            ShellPage.FindInTree(this)?.RegisterOpenRecord(ShellOpenRecordKind.Customer, customer.Id, customer.Name);
        }
    }
}
