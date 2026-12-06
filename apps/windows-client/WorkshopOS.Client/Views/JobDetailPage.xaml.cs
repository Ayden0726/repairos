using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.Storage.Pickers;
using WorkshopOS.Client.Controls;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class JobDetailPage : Page
{
    public JobDetailViewModel ViewModel { get; }

    public JobDetailPage()
    {
        ViewModel = App.Services.GetRequiredService<JobDetailViewModel>();
        InitializeComponent();
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.StopConsentPolling();
        ViewModel.JobId = e.Parameter?.ToString() ?? "";
        await ViewModel.LoadCommand.ExecuteAsync(null);
        var shell = ShellPage.FindInTree(this);
        var number = ViewModel.Bundle?.Job.Number;
        var title = string.IsNullOrWhiteSpace(number)
            ? ViewModel.CustomerName
            : $"{number} · {ViewModel.CustomerName}".Trim(' ', '·');
        if (shell is not null && !string.IsNullOrWhiteSpace(ViewModel.JobId))
            shell.RegisterOpenRecord(ShellOpenRecordKind.Job, ViewModel.JobId, string.IsNullOrWhiteSpace(title) ? ViewModel.JobId : title);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        ViewModel.StopConsentPolling();
        base.OnNavigatedFrom(e);
    }

    private void OpenQuoteBuilder_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(ViewModel.JobId))
            Frame?.Navigate(typeof(QuoteBuilderPage), ViewModel.JobId);
    }

    private async void AttachPhoto_Click(object sender, RoutedEventArgs e)
    {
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
        await ViewModel.UploadPhotoFromPathAsync(file.Path);
    }

    private async void AttachHandoverPhoto_Click(object sender, RoutedEventArgs e)
    {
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
        await ViewModel.UploadPhotoFromPathAsync(file.Path, "handover");
    }

    private async void CheckBox_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { Tag: string id }) await ViewModel.ToggleCheckAsync(id, true);
    }

    private async void CheckBox_Unchecked(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { Tag: string id }) await ViewModel.ToggleCheckAsync(id, false);
    }

    private async void CheckPass_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id }) await ViewModel.SetCheckAsync(id, "pass");
    }
    private async void CheckFail_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id }) await ViewModel.SetCheckAsync(id, "fail");
    }
    private async void CheckNa_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id }) await ViewModel.SetCheckAsync(id, "na");
    }

    private async void AdvanceStatus_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string status })
            await ViewModel.AdvanceStatusCommand.ExecuteAsync(status);
    }

    private async void LabourChoice_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Models.LabourChoiceDto choice })
            await ViewModel.ChooseLabourCommand.ExecuteAsync(choice);
    }

    private async void PartSearchAdd_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Models.InventoryPartDto part })
            await ViewModel.AttachSearchedPartCommand.ExecuteAsync(part);
    }

    private async void QuoteRemove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Models.QuoteLineDto line })
            await ViewModel.RemoveQuoteLineCommand.ExecuteAsync(line);
    }

    private async void QuoteQty_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Models.QuoteLineDto line })
            await ViewModel.BumpQuoteQtyCommand.ExecuteAsync(line);
    }

    private async void QuoteOptionSelect_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Models.QuoteOptionDto option })
            await ViewModel.SelectQuoteOptionAsync(option);
    }

    private async void ReceiveOrder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Models.JobSupplierOrderDto order })
            await ViewModel.ReceiveOpenOrderCommand.ExecuteAsync(order);
    }

    private async void ConfirmDeposit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Models.PaymentDto payment })
            await ViewModel.ConfirmPendingDepositCommand.ExecuteAsync(payment);
    }

    private async void CaptureSignature_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ViewModel.JobId)) return;

        var docBox = new ComboBox
        {
            Header = "Document",
            HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch,
            SelectedIndex = 0,
        };
        docBox.Items.Add(new ComboBoxItem { Content = "Intake / terms", Tag = "intake" });
        docBox.Items.Add(new ComboBoxItem { Content = "Quote approval", Tag = "quote" });
        docBox.Items.Add(new ComboBoxItem { Content = "Pickup", Tag = "pickup" });

        var panel = new SignatureCapturePanel
        {
            SignerName = string.IsNullOrWhiteSpace(ViewModel.CollectorName)
                ? ViewModel.CustomerName
                : ViewModel.CollectorName,
            Width = 520,
        };
        var stack = new StackPanel { Spacing = 12, Children = { docBox, panel } };

        var dialog = new ContentDialog
        {
            Title = "Capture signature",
            Content = stack,
            CloseButtonText = "Close",
            XamlRoot = XamlRoot,
            DefaultButton = ContentDialogButton.Close,
        };
        panel.Saved += async (_, args) =>
        {
            if (!string.IsNullOrWhiteSpace(args.Error))
            {
                ViewModel.Error = args.Error;
                return;
            }

            if (args.ImageDataUrl is null) return;
            var tag = (docBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "intake";
            await ViewModel.SaveJobSignatureAsync(tag, args.ImageDataUrl, args.SignerName);
            panel.ClearPad();
            dialog.Hide();
        };
        _ = await dialog.ShowAsync();
    }
}
