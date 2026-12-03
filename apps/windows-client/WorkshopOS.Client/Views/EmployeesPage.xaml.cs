using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.ApplicationModel.DataTransfer;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class EmployeesPage : Page
{
    public EmployeesViewModel ViewModel { get; }

    public EmployeesPage()
    {
        ViewModel = App.Services.GetRequiredService<EmployeesViewModel>();
        InitializeComponent();
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private async void Create_Click(object sender, RoutedEventArgs e)
    {
        var temporaryPassword = await ViewModel.CreateEmployeeAsync();
        if (!string.IsNullOrWhiteSpace(temporaryPassword))
            await ShowTemporaryPasswordDialogAsync("Temporary password", temporaryPassword);
    }

    private async void ResetPassword_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: EmployeeRow employee }) return;
        var temporaryPassword = await ViewModel.ResetPasswordAsync(employee);
        if (!string.IsNullOrWhiteSpace(temporaryPassword))
            await ShowTemporaryPasswordDialogAsync($"Temporary password · {employee.DisplayName}", temporaryPassword);
    }

    private async void Deactivate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: EmployeeRow employee })
            await ViewModel.DeactivateAsync(employee);
    }

    private async void Reactivate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: EmployeeRow employee })
            await ViewModel.ReactivateAsync(employee);
    }

    private async Task ShowTemporaryPasswordDialogAsync(string title, string temporaryPassword)
    {
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(new TextBlock
        {
            Text = "Copy this password now. It is only shown once.",
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(new TextBox
        {
            Text = temporaryPassword,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
        });

        var dialog = new ContentDialog
        {
            Title = title,
            Content = panel,
            PrimaryButtonText = "Copy",
            CloseButtonText = "Done",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            var package = new DataPackage();
            package.SetText(temporaryPassword);
            Clipboard.SetContent(package);
            ViewModel.Info = "Temporary password copied to the clipboard.";
        }
    }
}
