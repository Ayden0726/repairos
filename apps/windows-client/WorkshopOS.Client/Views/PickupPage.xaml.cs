using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.Controls;
using WorkshopOS.Client.Models;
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
        PickupSignaturePanel.Saved += async (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Error))
            {
                ViewModel.Error = e.Error;
                return;
            }

            if (e.ImageDataUrl is null) return;
            await ViewModel.SavePickupSignatureAsync(e.ImageDataUrl, e.SignerName);
            PickupSignaturePanel.ClearPad();
        };
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
            Frame?.Navigate(typeof(JobDetailPage), id);
    }

    private async void StartPickup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
            await ViewModel.OpenDeskForJobAsync(id);
    }

    private async void Match_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is PickupDeskMatchDto match)
            await ViewModel.SelectDeskMatchAsync(match.Id);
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

    private async void InPerson_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
            await ViewModel.ContactAsync(id, "in_person");
    }

    private async void Owner_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id }) return;
        var dialog = new ContentDialog
        {
            Title = "Owner collection review",
            Content = new TextBox
            {
                PlaceholderText = "Decision note — never auto-transfer ownership",
                AcceptsReturn = true,
                Height = 120,
            },
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            XamlRoot = XamlRoot,
        };
        var box = (TextBox)dialog.Content;
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            await ViewModel.OwnerDecisionAsync(id, box.Text);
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
