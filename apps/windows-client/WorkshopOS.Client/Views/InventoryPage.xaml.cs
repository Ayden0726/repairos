using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class InventoryPage : Page
{
    public InventoryViewModel ViewModel { get; }

    public InventoryPage()
    {
        ViewModel = App.Services.GetRequiredService<InventoryViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private async void Receive_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
            await ViewModel.ReceiveAsync(id, 1);
    }

    private async void Count_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: InventoryPartDto part }) return;
        var box = new TextBox { PlaceholderText = $"Current {part.OnHand}", Text = part.OnHand.ToString() };
        var dialog = new ContentDialog
        {
            Title = $"Count · {part.Name}",
            Content = box,
            PrimaryButtonText = "Save count",
            CloseButtonText = "Cancel",
            XamlRoot = XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && int.TryParse(box.Text, out var qty))
            await ViewModel.CountAsync(part.Id, qty);
    }

    private async void Label_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
            await ViewModel.OpenLabelAsync(id);
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: InventoryPartDto part })
            ViewModel.LoadIntoForm(part);
    }
}
