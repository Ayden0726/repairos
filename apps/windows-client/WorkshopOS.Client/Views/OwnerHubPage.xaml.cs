using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class OwnerHubPage : Page
{
    public OwnerHubViewModel ViewModel { get; }

    public OwnerHubPage()
    {
        ViewModel = App.Services.GetRequiredService<OwnerHubViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadCommand.ExecuteAsync(null);
    }
}
