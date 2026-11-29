using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class PickupPage : Page
{
    public PickupViewModel ViewModel { get; }

    public PickupPage()
    {
        ViewModel = App.Services.GetRequiredService<PickupViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
            Frame?.Navigate(typeof(JobDetailPage), id);
    }

    private async void Sms_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
            await ViewModel.ContactAsync(id, "sms");
    }

    private async void Call_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
            await ViewModel.ContactAsync(id, "call");
    }

    private async void Vm_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
            await ViewModel.ContactAsync(id, "voicemail");
    }

    private async void LadderSend_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
            await ViewModel.SendLadderAsync(id);
    }

    private async void StorageFee_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
            await ViewModel.ToggleStorageFeeAsync(id, true);
    }
}
