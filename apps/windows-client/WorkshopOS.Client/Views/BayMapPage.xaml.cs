using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class BayMapPage : Page
{
    public BayMapViewModel ViewModel { get; }

    public BayMapPage()
    {
        ViewModel = App.Services.GetRequiredService<BayMapViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadCommand.ExecuteAsync(null);
    }
}
