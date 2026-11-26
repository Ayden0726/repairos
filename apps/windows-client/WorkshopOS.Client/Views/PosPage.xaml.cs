using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class PosPage : Page
{
    public PosViewModel ViewModel { get; }
    public PosPage()
    {
        ViewModel = App.Services.GetRequiredService<PosViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadTradeInsCommand.ExecuteAsync(null);
    }
}
