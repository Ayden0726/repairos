using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class CustomersPage : Page
{
    public CustomersViewModel ViewModel { get; }
    public CustomersPage()
    {
        ViewModel = App.Services.GetRequiredService<CustomersViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadCommand.ExecuteAsync(null);
    }
}
