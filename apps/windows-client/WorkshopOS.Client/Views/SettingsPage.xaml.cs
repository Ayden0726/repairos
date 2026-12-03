using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class SettingsPage : Page
{
    public SettingsViewModel ViewModel { get; }
    private string? _navSection;

    public SettingsPage()
    {
        ViewModel = App.Services.GetRequiredService<SettingsViewModel>();
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            await ViewModel.LoadCommand.ExecuteAsync(null);
            ScrollToNavSection();
        };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _navSection = e.Parameter as string;
        ScrollToNavSection();
    }

    private void ScrollToNavSection()
    {
        if (!string.Equals(_navSection, "people", StringComparison.OrdinalIgnoreCase))
            return;
        if (PeopleSection.Visibility != Visibility.Visible)
            return;
        PeopleSection.StartBringIntoView();
    }

    private void Pin_PasswordChanged(object sender, RoutedEventArgs e) => ViewModel.Pin = PinBox.Password;
    private void PinConfirm_PasswordChanged(object sender, RoutedEventArgs e) => ViewModel.PinConfirm = PinConfirmBox.Password;
    private void NewPassword_PasswordChanged(object sender, RoutedEventArgs e) => ViewModel.NewPassword = NewPasswordBox.Password;
    private void NewPin_PasswordChanged(object sender, RoutedEventArgs e) => ViewModel.NewPin = NewPinBox.Password;
    private void SmsKey_PasswordChanged(object sender, RoutedEventArgs e) => ViewModel.SmsApiKey = SmsKeyBox.Password;
    private void ImeiKey_PasswordChanged(object sender, RoutedEventArgs e) => ViewModel.ImeiApiKey = ImeiKeyBox.Password;
    private void SquareToken_PasswordChanged(object sender, RoutedEventArgs e) => ViewModel.SquareAccessToken = SquareTokenBox.Password;

    private void ServiceEdit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PresetDto preset })
            ViewModel.EditService(preset);
    }

    private async void ServiceDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PresetDto preset })
            await ViewModel.DeleteServiceCommand.ExecuteAsync(preset);
    }

    private void CatalogueEdit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RepairServiceDto service })
            ViewModel.EditCatalogueService(service);
    }

    private async void CatalogueToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RepairServiceDto service })
            await ViewModel.ToggleCatalogueServiceCommand.ExecuteAsync(service);
    }

    private async void SetRole_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PersonRow person })
            await ViewModel.SetPersonRoleCommand.ExecuteAsync(person);
    }

    private async void Deactivate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PersonRow person })
            await ViewModel.DeactivatePersonCommand.ExecuteAsync(person);
    }

    private async void Activate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PersonRow person })
            await ViewModel.ActivatePersonCommand.ExecuteAsync(person);
    }
}
