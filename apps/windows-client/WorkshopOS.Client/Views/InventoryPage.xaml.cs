using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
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

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is string q && !string.IsNullOrWhiteSpace(q))
            ViewModel.Query = q;
    }

    private async void AddPart_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.ClearForm();
        await ShowPartEditorAsync("Add part");
    }

    private async void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: InventoryPartDto part }) return;
        ViewModel.LoadIntoForm(part);
        await ShowPartEditorAsync($"Edit · {part.Name}");
    }

    private async Task ShowPartEditorAsync(string title)
    {
        var isNew = string.IsNullOrWhiteSpace(ViewModel.EditingPartId);
        var sku = Field(isNew ? "SKU (blank = auto)" : "SKU", ViewModel.NewSku);
        var barcode = Field(isNew ? "Barcode (blank = same as SKU)" : "Barcode", ViewModel.NewBarcode);
        var name = Field("Name *", ViewModel.NewName);
        var models = Field("Models", ViewModel.NewModels);
        var cost = Field("Buy price $ *", ViewModel.NewCost);
        var markup = Field("Markup % (blank = shop default)", ViewModel.NewMarkup);
        var sell = Field("Sell $ override (optional)", ViewModel.NewSell);
        var bin = Field("Bin", ViewModel.NewBin);
        var reorder = Field("Reorder at", ViewModel.NewReorder);
        var supplier = Field("Supplier", ViewModel.NewSupplier);
        var locationItems = new List<StorageLocationDto>
        {
            new() { Id = "", Code = "(none)", Name = "No location", Kind = "" },
        };
        locationItems.AddRange(ViewModel.Locations);
        var locationBox = new ComboBox
        {
            Header = "Storage location",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            DisplayMemberPath = "DisplayLine",
            SelectedValuePath = "Id",
            ItemsSource = locationItems,
        };
        if (!string.IsNullOrWhiteSpace(ViewModel.NewLocationId))
            locationBox.SelectedValue = ViewModel.NewLocationId;
        else
            locationBox.SelectedIndex = 0;

        var panel = new StackPanel { Spacing = 8, Width = 420 };
        panel.Children.Add(new TextBlock
        {
            Text = "Leave SKU blank to auto-build from the name (e.g. iPhone 15 Pro soft OLED screen → IP15PSCRSO). Enter buy price + markup % (blank markup = shop default). Sell $ is an optional fixed override.",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            Opacity = 0.8,
        });
        foreach (var box in new[] { sku, barcode, name, models, cost, markup, sell, bin, reorder, supplier })
            panel.Children.Add(box);
        panel.Children.Add(locationBox);

        var dialog = new ContentDialog
        {
            Title = title,
            Content = new ScrollViewer { Content = panel, MaxHeight = 520 },
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        ViewModel.NewSku = sku.Text ?? "";
        ViewModel.NewBarcode = barcode.Text ?? "";
        ViewModel.NewName = name.Text ?? "";
        ViewModel.NewModels = models.Text ?? "";
        ViewModel.NewCost = cost.Text ?? "0";
        ViewModel.NewMarkup = markup.Text ?? "";
        ViewModel.NewSell = sell.Text ?? "";
        ViewModel.NewBin = bin.Text ?? "";
        ViewModel.NewReorder = reorder.Text ?? "2";
        ViewModel.NewSupplier = supplier.Text ?? "";
        ViewModel.NewLocationId = locationBox.SelectedValue as string;
        if (string.IsNullOrWhiteSpace(ViewModel.NewLocationId))
            ViewModel.NewLocationId = null;
        await ViewModel.SavePartCommand.ExecuteAsync(null);
    }

    private static TextBox Field(string header, string value) =>
        new() { Header = header, Text = value, HorizontalAlignment = HorizontalAlignment.Stretch };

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
}
