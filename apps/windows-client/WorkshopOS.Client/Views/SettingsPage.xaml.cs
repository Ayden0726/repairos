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
        if (string.Equals(_navSection, "people", StringComparison.OrdinalIgnoreCase))
        {
            if (PeopleSection.Visibility == Visibility.Visible)
                PeopleSection.StartBringIntoView();
            return;
        }

        if (string.Equals(_navSection, "roles", StringComparison.OrdinalIgnoreCase))
        {
            if (RolesSection.Visibility == Visibility.Visible)
                RolesSection.StartBringIntoView();
            return;
        }

        if (string.Equals(_navSection, "backup", StringComparison.OrdinalIgnoreCase))
        {
            if (BackupRecoverySection.Visibility == Visibility.Visible)
                BackupRecoverySection.StartBringIntoView();
        }
    }

    private void SettingsSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        var q = (SettingsSearchBox.Text ?? "").Trim();
        if (SettingsScroller.Content is not Panel root) return;
        foreach (var child in root.Children)
        {
            if (child is not Border border) continue;
            if (border.Child is not Panel inner) continue;
            var title = inner.Children.OfType<TextBlock>().FirstOrDefault()?.Text ?? "";
            var hay = $"{title} {CollectText(inner)}".ToLowerInvariant();
            border.Visibility = string.IsNullOrWhiteSpace(q) || hay.Contains(q.ToLowerInvariant())
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
    }

    private static string CollectText(Panel panel)
    {
        var bits = new List<string>();
        foreach (var child in panel.Children)
        {
            if (child is TextBlock tb && !string.IsNullOrWhiteSpace(tb.Text)) bits.Add(tb.Text);
            else if (child is Panel nested) bits.Add(CollectText(nested));
        }
        return string.Join(' ', bits);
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

    private void SelectCustomRole_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: CustomRoleDto role })
            ViewModel.SelectCustomRoleCommand.Execute(role);
    }

    private async void DuplicateCustomRole_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: CustomRoleDto role })
            await ViewModel.DuplicateCustomRoleCommand.ExecuteAsync(role);
    }

    private async void DeleteCustomRole_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: CustomRoleDto role })
            await ViewModel.DeleteCustomRoleCommand.ExecuteAsync(role);
    }

    private void ConsentWarningEdit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ConsentWarningDto warning })
            ViewModel.EditConsentWarning(warning);
    }

    private async void ConsentWarningDeactivate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ConsentWarningDto warning })
            await ViewModel.DeactivateConsentWarningCommand.ExecuteAsync(warning);
    }
}
