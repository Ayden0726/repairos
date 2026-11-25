using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.ViewModels;
using WorkshopOS.Contracts.Auth;
using WorkshopOS.Contracts.Common;
using WorkshopOS.Contracts.Finance;
using WorkshopOS.Contracts.Operations;

namespace WorkshopOS.Client.Views;

public sealed partial class SettingsPage : Page
{
    public UsersViewModel Users { get; }
    public BackupsViewModel Backups { get; }
    public AuditLogViewModel AuditLog { get; }
    public PrintersViewModel Printers { get; }
    public LocationsViewModel Sites { get; }
    private bool _themeComboReady;
    private bool _startupToggleReady;
    private bool _usersLoaded;
    private bool _backupsLoaded;
    private bool _printersLoaded;
    private bool _auditLoaded;
    private bool _pricingLoaded;
    private bool _promosLoaded;
    private bool _offeredLoaded;
    private OfferedRepairsDto _offered = new(Array.Empty<OfferedDeviceDto>());
    private readonly List<OfferServiceRow> _offerServices = new();
    private readonly List<PromoCodeDto> _promoCodes = new();
    private bool _servicesLoaded;
    private bool _taxLoaded;
    private bool _posLoaded;
    private bool _credentialsLoaded;
    private bool _deviceIdLoaded;
    private bool _connectionHealthLoaded;
    private bool _sitesLoaded;
    private bool _workshopStyleReady;
    private string? _initialSection;
    private readonly ObservableCollection<ModuleToggleItem> _moduleToggles = new();
    private PricingSettingsDto? _pricing;
    private BusinessProfileDto? _business;
    private WorkshopStyleSettingsDto? _workshopStyle;
    private IntegrationCredentialDto? _selectedCredential;
    private IReadOnlyList<IntegrationProviderInfoDto> _providers = Array.Empty<IntegrationProviderInfoDto>();

    public SettingsPage()
    {
        Users = App.Services.GetRequiredService<UsersViewModel>();
        Backups = new BackupsViewModel(App.Services.GetRequiredService<ApiClient>());
        AuditLog = new AuditLogViewModel(App.Services.GetRequiredService<ApiClient>());
        Printers = new PrintersViewModel(App.Services.GetRequiredService<ApiClient>());
        Sites = new LocationsViewModel(App.Services.GetRequiredService<ApiClient>());
        InitializeComponent();
        Loaded += SettingsPage_Loaded;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _initialSection = e.Parameter as string;
    }

    private async void SettingsPage_Loaded(object sender, RoutedEventArgs e)
    {
        ClientVersionText.Text = ClientAppInfo.BannerText;
        var settings = App.Services.GetRequiredService<IAppSettingsStore>();
        SelectThemeCombo(settings.Theme);
        _themeComboReady = true;
        ThemeStatusText.Text = $"Current: {settings.Theme}";

        // Prefer live registry state; fall back to saved preference if Run key is empty.
        var startupOn = WindowsStartupService.IsEnabled() || settings.StartWithWindows;
        _startupToggleReady = false;
        StartWithWindowsToggle.IsOn = startupOn;
        _startupToggleReady = true;
        if (startupOn && !WindowsStartupService.IsEnabled())
        {
            var err = WindowsStartupService.SetEnabled(true);
            StartWithWindowsStatusText.Text = err is null
                ? "Registered to start at Windows sign-in."
                : err;
        }
        else
        {
            StartWithWindowsStatusText.Text = startupOn
                ? "Registered to start at Windows sign-in."
                : $"Off — {ClientBrand.AppName} will not open until you launch it.";
        }

        ServerUrlText.Text = string.IsNullOrWhiteSpace(settings.ServerUrl)
            ? "No server saved."
            : $"Connected server: {settings.ServerUrl}";

        // Style must load before ApplyRoleVisibility so home slim can hide full-shop tabs.
        await LoadWorkshopStyleAsync();
        ApplyRoleVisibility();
        RefreshSettingsSectionCombo();
        PopulateLabIdeas();
        _ = RefreshPairingCodeAsync(silent: true);

        RestartCommandsBox.Text =
            "cd ~/workshopos\n" +
            "chmod +x scripts/*.sh\n" +
            "./scripts/get-workshopos.sh --update";

        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var profile = await api.GetAsync<BusinessProfileDto>("api/settings/business");
            _business = profile;
            SummaryText.Text =
                $"{profile.Name}\n{profile.Phone} · {profile.Email}\nTax {(profile.GstRegistered ? "enabled" : "off")} at {profile.GstRate:P0} · {profile.Currency} · {(profile.GstInclusive ? "inclusive" : "exclusive")}";
        }
        catch (Exception ex)
        {
            SummaryText.Text = ex.Message;
        }

        if (string.Equals(_initialSection, "pricing", StringComparison.OrdinalIgnoreCase))
            SelectPivotTag("pricing");
        else if (string.Equals(_initialSection, "services", StringComparison.OrdinalIgnoreCase))
            SelectPivotTag("services");
        else if (string.Equals(_initialSection, "tax", StringComparison.OrdinalIgnoreCase))
            SelectPivotTag("tax");
        else if (string.Equals(_initialSection, "pos", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(_initialSection, "modules", StringComparison.OrdinalIgnoreCase))
            SelectPivotTag("pos");
        else if (string.Equals(_initialSection, "integrations", StringComparison.OrdinalIgnoreCase))
            SelectPivotTag("integrations");
        else if (string.Equals(_initialSection, "deviceid", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(_initialSection, "device", StringComparison.OrdinalIgnoreCase))
            SelectPivotTag("deviceid");
        else if (string.Equals(_initialSection, "users", StringComparison.OrdinalIgnoreCase))
            SelectPivotTag("users");
        else if (string.Equals(_initialSection, "backups", StringComparison.OrdinalIgnoreCase))
            SelectPivotTag("backups");
        else if (string.Equals(_initialSection, "sites", StringComparison.OrdinalIgnoreCase))
            SelectPivotTag("sites");
        else if (string.Equals(_initialSection, "connection", StringComparison.OrdinalIgnoreCase))
            SelectPivotTag("connection");
    }

    private bool _sectionComboReady;

    private void RefreshSettingsSectionCombo()
    {
        _sectionComboReady = false;
        SettingsSectionCombo.Items.Clear();
        ComboBoxItem? selected = null;
        foreach (var item in SettingsPivot.Items.OfType<PivotItem>())
        {
            if (item.Visibility != Visibility.Visible) continue;
            var label = item.Header as string ?? item.Tag as string ?? "Section";
            var box = new ComboBoxItem { Content = label, Tag = item };
            SettingsSectionCombo.Items.Add(box);
            if (ReferenceEquals(SettingsPivot.SelectedItem, item))
                selected = box;
        }

        SettingsSectionCombo.SelectedItem = selected ?? SettingsSectionCombo.Items.OfType<ComboBoxItem>().FirstOrDefault();
        SettingsSectionCombo.Visibility = SettingsSectionCombo.Items.Count > 4
            ? Visibility.Visible
            : Visibility.Collapsed;
        _sectionComboReady = true;
    }

    private void SettingsSectionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_sectionComboReady) return;
        if (SettingsSectionCombo.SelectedItem is ComboBoxItem { Tag: PivotItem pivot })
            SettingsPivot.SelectedItem = pivot;
    }

    private void SelectPivotTag(string tag)
    {
        foreach (var item in SettingsPivot.Items.OfType<PivotItem>())
        {
            if (string.Equals(item.Tag as string, tag, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(item.Header as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                SettingsPivot.SelectedItem = item;
                return;
            }
        }
    }

    private static string? PivotTag(Pivot pivot) =>
        (pivot.SelectedItem as PivotItem)?.Tag as string;

    private void SelectThemeCombo(string theme)
    {
        foreach (var item in ThemeCombo.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(item.Tag as string, theme, StringComparison.OrdinalIgnoreCase))
            {
                ThemeCombo.SelectedItem = item;
                return;
            }
        }
        ThemeCombo.SelectedIndex = 0;
    }

    private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_themeComboReady) return;
        if (ThemeCombo.SelectedItem is not ComboBoxItem item || item.Tag is not string tag) return;
        var settings = App.Services.GetRequiredService<IAppSettingsStore>();
        settings.Theme = tag;
        ThemeService.ApplyFromStore(settings);
        ThemeStatusText.Text = $"Applied: {settings.Theme}";
    }

    private async Task LoadWorkshopStyleAsync()
    {
        _workshopStyleReady = false;
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            _workshopStyle = await api.GetAsync<WorkshopStyleSettingsDto>("api/settings/workshop-style");
            foreach (var item in WorkshopStyleCombo.Items.OfType<ComboBoxItem>())
            {
                if (string.Equals(item.Tag as string, _workshopStyle.Style, StringComparison.OrdinalIgnoreCase))
                {
                    WorkshopStyleCombo.SelectedItem = item;
                    break;
                }
            }
            BeginnerTipsToggle.IsOn = _workshopStyle.ShowBeginnerTips;
            WorkshopStyleStatusText.Text = WorkshopStyles.IsHome(_workshopStyle.Style)
                ? "Home mode — simple bench tools."
                : "Full shop — every module available.";
            ApplySettingsSlim();
        }
        catch (Exception ex)
        {
            WorkshopStyleStatusText.Text = $"Could not load workshop profile: {ex.Message}";
        }
        finally
        {
            _workshopStyleReady = true;
        }
    }

    private void WorkshopStyleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Selection alone does not save — user clicks Save workshop profile.
    }

    private void BeginnerTipsToggle_Toggled(object sender, RoutedEventArgs e)
    {
        // Saved with Save workshop profile.
    }

    private async void SaveWorkshopStyle_Click(object sender, RoutedEventArgs e)
    {
        if (!_workshopStyleReady) return;
        var tag = (WorkshopStyleCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? WorkshopStyles.FullShop;
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            _workshopStyle = await api.PutAsync<UpdateWorkshopStyleRequest, WorkshopStyleSettingsDto>(
                "api/settings/workshop-style",
                new UpdateWorkshopStyleRequest(tag, BeginnerTipsToggle.IsOn));
            WorkshopStyleStatusText.Text = WorkshopStyles.IsHome(_workshopStyle.Style)
                ? "Saved Home mode. Sign out and back in to refresh the nav."
                : "Saved Full shop. Sign out and back in to refresh the nav.";
            ApplyRoleVisibility();
            RefreshSettingsSectionCombo();
        }
        catch (Exception ex)
        {
            WorkshopStyleStatusText.Text = ex.Message;
        }
    }

    private void StartWithWindowsToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_startupToggleReady) return;
        var settings = App.Services.GetRequiredService<IAppSettingsStore>();
        var enable = StartWithWindowsToggle.IsOn;
        var err = WindowsStartupService.SetEnabled(enable);
        if (err is not null)
        {
            _startupToggleReady = false;
            StartWithWindowsToggle.IsOn = !enable;
            _startupToggleReady = true;
            StartWithWindowsStatusText.Text = err;
            return;
        }

        settings.StartWithWindows = enable;
        StartWithWindowsStatusText.Text = enable
            ? "Registered to start at Windows sign-in."
            : $"Off — {ClientBrand.AppName} will not open until you launch it.";
    }

    private async void SettingsPivot_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_sectionComboReady)
        {
            foreach (var box in SettingsSectionCombo.Items.OfType<ComboBoxItem>())
            {
                if (ReferenceEquals(box.Tag, SettingsPivot.SelectedItem))
                {
                    SettingsSectionCombo.SelectedItem = box;
                    break;
                }
            }
        }

        var tag = PivotTag(SettingsPivot);
        if (string.Equals(tag, "pricing", StringComparison.OrdinalIgnoreCase))
        {
            _pricingLoaded = true;
            await LoadPricingAsync();
        }
        else if (string.Equals(tag, "promos", StringComparison.OrdinalIgnoreCase))
        {
            if (!_promosLoaded)
            {
                _promosLoaded = true;
                await LoadPromosAsync();
            }
        }
        else if (string.Equals(tag, "offered", StringComparison.OrdinalIgnoreCase))
        {
            if (!_offeredLoaded)
            {
                _offeredLoaded = true;
                await LoadOfferedAsync();
            }
        }
        else if (string.Equals(tag, "services", StringComparison.OrdinalIgnoreCase))
        {
            _servicesLoaded = true;
            await LoadServicesAsync();
        }
        else if (string.Equals(tag, "tax", StringComparison.OrdinalIgnoreCase))
        {
            _taxLoaded = true;
            await LoadTaxAsync();
        }
        else if (string.Equals(tag, "pos", StringComparison.OrdinalIgnoreCase))
        {
            _posLoaded = true;
            await LoadPosAsync();
        }
        else if (string.Equals(tag, "integrations", StringComparison.OrdinalIgnoreCase))
        {
            _credentialsLoaded = true;
            await LoadCredentialsAsync();
        }
        else if (string.Equals(tag, "deviceid", StringComparison.OrdinalIgnoreCase))
        {
            _deviceIdLoaded = true;
            await LoadDeviceIdAsync();
        }
        else if (string.Equals(tag, "users", StringComparison.OrdinalIgnoreCase) && !_usersLoaded)
        {
            _usersLoaded = true;
            await RefreshUsersUiAsync();
        }
        else if (string.Equals(tag, "backups", StringComparison.OrdinalIgnoreCase) && !_backupsLoaded)
        {
            _backupsLoaded = true;
            await RefreshBackupsUiAsync();
        }
        else if (string.Equals(tag, "printers", StringComparison.OrdinalIgnoreCase) && !_printersLoaded)
        {
            await RefreshPrintersUiAsync();
        }
        else if (string.Equals(tag, "audit", StringComparison.OrdinalIgnoreCase) && !_auditLoaded)
        {
            _auditLoaded = true;
            await RefreshAuditUiAsync();
        }
        else if (string.Equals(tag, "sites", StringComparison.OrdinalIgnoreCase) && !_sitesLoaded)
        {
            _sitesLoaded = true;
            await RefreshSitesUiAsync();
        }
        else if ((tag is null || string.Equals(tag, "connection", StringComparison.OrdinalIgnoreCase)
                  || string.Equals((SettingsPivot.SelectedItem as PivotItem)?.Header as string, "Connection", StringComparison.OrdinalIgnoreCase))
                 && !_connectionHealthLoaded
                 && SettingsPivot.SelectedItem == ConnectionPivot)
        {
            _connectionHealthLoaded = true;
            RefreshOfflineQueueStatus();
            await CheckHealthAsync();
        }
    }

    private async Task LoadPricingAsync()
    {
        PricingErrorText.Text = string.Empty;
        PricingStatusText.Text = "Loading pricing settings…";
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            _pricing = await api.GetAsync<PricingSettingsDto>("api/pricing/settings");
            DefaultLabourBox.Value = (double)_pricing.Labour.DefaultLabourFee;
            MinLabourBox.Value = (double)_pricing.Labour.MinimumLabourFee;
            DifficultyPricingCheck.IsChecked = _pricing.Labour.DifficultyPricingEnabled;
            SelectComboString(MarkupMethodCombo, _pricing.Parts.MarkupMethod);
            DefaultMarkupBox.Value = (double)_pricing.Parts.DefaultMarkupPercent;
            FixedMarkupBox.Value = (double)_pricing.Parts.FixedMarkupAmount;
            MinPartProfitBox.Value = (double)_pricing.Parts.MinimumPartProfit;
            MinMarginBox.Value = (double)_pricing.Profitability.MinimumGrossMarginPercent;
            WarnMarginBox.Value = (double)_pricing.Profitability.WarnBelowMarginPercent;
            ApprovalRequiredCheck.IsChecked = _pricing.Profitability.ManagerApprovalRequired;
            SelectComboString(RoundingCombo, _pricing.Rounding.Method);
            MaxTechDiscountBox.Value = (double)_pricing.Discounts.MaxTechDiscountPercent;
            ValidityDaysBox.Value = _pricing.Quote.DefaultValidityDays;
            AutoExpireCheck.IsChecked = _pricing.Quote.AutoExpire;
            var tiers = await api.GetAsync<MarkupTierDto[]>("api/pricing/tiers");
            TiersList.ItemsSource = tiers.Select(t => $"{t.MinCost:0.##}–{t.MaxCost?.ToString("0.##") ?? "∞"} @ {t.MarkupPercent:0.##}%").ToList();
            PricingStatusText.Text =
                $"Loaded from server — markup {_pricing.Parts.DefaultMarkupPercent:0.##}% · labour ${_pricing.Labour.DefaultLabourFee:0.##} · {_pricing.Parts.MarkupMethod} · round {_pricing.Rounding.Method}.";
        }
        catch (Exception ex)
        {
            PricingStatusText.Text = string.Empty;
            PricingErrorText.Text = FormatPricingError(ex.Message);
        }
    }

    private static string FormatPricingError(string message)
    {
        if (message.Contains("404", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("Not Found", StringComparison.OrdinalIgnoreCase))
            return "Server outdated — update/restart WorkshopOS server so /api/catalogue/* and /api/pricing/* exist "
                + "(git fetch + reset --hard origin/main, then ./scripts/restart-workshopos.sh --update), then reconnect. "
                + message;
        return message;
    }

    private static void SelectComboString(ComboBox combo, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            combo.SelectedIndex = -1;
            return;
        }
        foreach (var item in combo.Items)
        {
            var text = item as string ?? (item as ComboBoxItem)?.Content as string;
            if (text is not null && text.Equals(value, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                return;
            }
        }
        combo.SelectedItem = value;
    }

    private static decimal ReadMoney(NumberBox box, decimal fallback)
    {
        var v = box.Value;
        if (double.IsNaN(v) || double.IsInfinity(v)) return fallback;
        return (decimal)v;
    }

    private static int ReadInt(NumberBox box, int fallback)
    {
        var v = box.Value;
        if (double.IsNaN(v) || double.IsInfinity(v)) return fallback;
        return (int)Math.Round(v, MidpointRounding.AwayFromZero);
    }

    private async void SavePricing_Click(object sender, RoutedEventArgs e)
    {
        PricingErrorText.Text = string.Empty;
        PricingStatusText.Text = "Saving pricing settings…";
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            // Always re-fetch so DifficultyLevels / Tax survive and we don't PUT a stale partial DTO.
            var current = await api.GetAsync<PricingSettingsDto>("api/pricing/settings");
            var updated = current with
            {
                Labour = current.Labour with
                {
                    DefaultLabourFee = ReadMoney(DefaultLabourBox, current.Labour.DefaultLabourFee),
                    MinimumLabourFee = ReadMoney(MinLabourBox, current.Labour.MinimumLabourFee),
                    DifficultyPricingEnabled = DifficultyPricingCheck.IsChecked == true
                },
                Parts = current.Parts with
                {
                    MarkupMethod = ReadComboString(MarkupMethodCombo) ?? current.Parts.MarkupMethod ?? "FlatPercent",
                    DefaultMarkupPercent = ReadMoney(DefaultMarkupBox, current.Parts.DefaultMarkupPercent),
                    FixedMarkupAmount = ReadMoney(FixedMarkupBox, current.Parts.FixedMarkupAmount),
                    MinimumPartProfit = ReadMoney(MinPartProfitBox, current.Parts.MinimumPartProfit)
                },
                Profitability = current.Profitability with
                {
                    MinimumGrossMarginPercent = ReadMoney(MinMarginBox, current.Profitability.MinimumGrossMarginPercent),
                    WarnBelowMarginPercent = ReadMoney(WarnMarginBox, current.Profitability.WarnBelowMarginPercent),
                    ManagerApprovalRequired = ApprovalRequiredCheck.IsChecked == true
                },
                Rounding = current.Rounding with
                {
                    Method = ReadComboString(RoundingCombo) ?? current.Rounding.Method ?? "End9"
                },
                Discounts = current.Discounts with
                {
                    MaxTechDiscountPercent = ReadMoney(MaxTechDiscountBox, current.Discounts.MaxTechDiscountPercent)
                },
                Quote = current.Quote with
                {
                    DefaultValidityDays = ReadInt(ValidityDaysBox, current.Quote.DefaultValidityDays > 0 ? current.Quote.DefaultValidityDays : 14),
                    AutoExpire = AutoExpireCheck.IsChecked == true
                }
            };
            _pricing = await api.PutAsync<PricingSettingsDto, PricingSettingsDto>("api/pricing/settings", updated);
            // Prove persistence: reload from GET and reflect server values in the UI.
            await LoadPricingAsync();
            PricingStatusText.Text =
                $"Saved and verified — markup {_pricing!.Parts.DefaultMarkupPercent:0.##}% · labour ${_pricing.Labour.DefaultLabourFee:0.##} · {_pricing.Parts.MarkupMethod}.";
            PricingErrorText.Text = string.Empty;
        }
        catch (Exception ex)
        {
            PricingStatusText.Text = string.Empty;
            PricingErrorText.Text = $"Save failed: {ex.Message}";
        }
    }

    private static string? ReadComboString(ComboBox combo) =>
        combo.SelectedItem as string
        ?? (combo.SelectedItem as ComboBoxItem)?.Content as string
        ?? combo.SelectedItem?.ToString();

    private async void AddTier_Click(object sender, RoutedEventArgs e)
    {
        PricingErrorText.Text = string.Empty;
        PricingStatusText.Text = "Adding markup tier…";
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var maxVal = TierMaxBox.Value;
            decimal? max = !double.IsNaN(maxVal) && maxVal > 0 ? (decimal)maxVal : null;
            await api.PostAsync<UpsertMarkupTierRequest, MarkupTierDto>("api/pricing/tiers",
                new UpsertMarkupTierRequest(null, ReadMoney(TierMinBox, 0m), max, ReadMoney(TierPctBox, 0m), 0));
            await LoadPricingAsync();
            PricingStatusText.Text = "Markup tier saved.";
        }
        catch (Exception ex)
        {
            PricingStatusText.Text = string.Empty;
            PricingErrorText.Text = $"Tier save failed: {ex.Message}";
        }
    }

    private Guid? _editingServiceId;
    private List<CatalogueServiceDto> _catalogueServicesCache = new();

    private async Task LoadServicesAsync()
    {
        ServicesErrorText.Text = string.Empty;
        ServicesStatusText.Text = "Loading catalogue…";
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var cats = await api.GetAsync<CatalogueCategoryDto[]>("api/catalogue/categories");
            CatalogueCategoriesList.ItemsSource = cats
                .Select(c => $"{c.SortOrder}. {c.Name} ({c.Key}) · {c.ServiceCount} services · {c.DeviceType}")
                .ToList();
            _catalogueServicesCache = (await api.GetAsync<CatalogueServiceDto[]>("api/catalogue/services?activeOnly=false")).ToList();
            ApplyCatalogueFilter();
            var bundles = await api.GetAsync<CatalogueBundleDto[]>("api/catalogue/bundles?expand=true");
            CatalogueBundlesList.ItemsSource = bundles
                .Select(b => $"{b.Name} ({b.Code}) · ${b.BundlePrice?.ToString("0.##") ?? "—"} · {b.ServicePricingIds.Count} services")
                .ToList();
            ServicesStatusText.Text = $"{cats.Length} categories · {_catalogueServicesCache.Count} services · {bundles.Length} bundles";
        }
        catch (Exception ex)
        {
            ServicesStatusText.Text = string.Empty;
            ServicesErrorText.Text = FormatPricingError(ex.Message);
        }
    }

    private void ApplyCatalogueFilter()
    {
        var q = (CatalogueSearchBox.Text ?? string.Empty).Trim();
        IEnumerable<CatalogueServiceDto> rows = _catalogueServicesCache;
        if (!string.IsNullOrWhiteSpace(q))
        {
            rows = rows.Where(s =>
                (s.Name?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (s.Code?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (s.Subcategory?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false));
        }
        CatalogueServicesList.ItemsSource = rows
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
            .Select(s => new CatalogueServiceListItem(s,
                $"{(s.IsActive ? "" : "[off] ")}{s.Code} · {s.Name} · ${s.DefaultLabourFee:0.##} · {s.EstimatedMinutes}m · warranty {s.WarrantyDays ?? 0}d"))
            .ToList();
    }

    private void CatalogueSearch_TextChanged(object sender, TextChangedEventArgs e) => ApplyCatalogueFilter();

    private async void ServicesRefresh_Click(object sender, RoutedEventArgs e) => await LoadServicesAsync();

    private async void ServicesImport_Click(object sender, RoutedEventArgs e)
    {
        ServicesErrorText.Text = string.Empty;
        ServicesStatusText.Text = "Importing seed catalogue…";
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var result = await api.PostAsync<CatalogueImportResultDto>("api/catalogue/import?force=true");
            ServicesStatusText.Text = result.AlreadyCurrent
                ? $"Catalogue already at {result.Version}."
                : $"Imported {result.Version}: {result.ServicesUpserted} services, {result.CategoriesUpserted} categories.";
            await LoadServicesAsync();
        }
        catch (Exception ex)
        {
            ServicesStatusText.Text = string.Empty;
            ServicesErrorText.Text = $"Import failed: {ex.Message}";
        }
    }

    private void CatalogueServicesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CatalogueServicesList.SelectedItem is not CatalogueServiceListItem item) return;
        var s = item.Service;
        _editingServiceId = s.Id;
        ServiceNameBox.Text = s.Name;
        ServiceCodeBox.Text = s.Code ?? string.Empty;
        ServiceCategoryBox.Text = s.Category ?? s.CategoryName ?? string.Empty;
        ServiceSubcategoryBox.Text = s.Subcategory ?? string.Empty;
        ServiceLabourBox.Value = (double)s.DefaultLabourFee;
        ServiceFeeBox.Value = (double)s.ServiceFee;
        ServiceMinutesBox.Value = s.EstimatedMinutes ?? double.NaN;
        ServiceWarrantyBox.Value = s.WarrantyDays ?? double.NaN;
        ServiceCustomerDescBox.Text = s.CustomerDescription ?? string.Empty;
        ServiceTechNotesBox.Text = s.TechNotes ?? string.Empty;
        ServiceMarkupBox.Value = s.DefaultPartMarkupPercent is decimal m ? (double)m : double.NaN;
        ServiceActiveCheck.IsChecked = s.IsActive;
        ServicePartsRequiredCheck.IsChecked = s.PartsRequired;
        ServiceSerialRequiredCheck.IsChecked = s.SerialRequired;
    }

    private void ClearServiceForm_Click(object sender, RoutedEventArgs e)
    {
        _editingServiceId = null;
        CatalogueServicesList.SelectedItem = null;
        ServiceNameBox.Text = string.Empty;
        ServiceCodeBox.Text = string.Empty;
        ServiceCategoryBox.Text = string.Empty;
        ServiceSubcategoryBox.Text = string.Empty;
        ServiceLabourBox.Value = 50;
        ServiceFeeBox.Value = 0;
        ServiceMinutesBox.Value = 40;
        ServiceWarrantyBox.Value = 90;
        ServiceCustomerDescBox.Text = string.Empty;
        ServiceTechNotesBox.Text = string.Empty;
        ServiceMarkupBox.Value = double.NaN;
        ServiceActiveCheck.IsChecked = true;
        ServicePartsRequiredCheck.IsChecked = false;
        ServiceSerialRequiredCheck.IsChecked = false;
    }

    private async void SaveService_Click(object sender, RoutedEventArgs e)
    {
        ServicesErrorText.Text = string.Empty;
        ServicesStatusText.Text = "Saving service…";
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var name = (ServiceNameBox.Text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name))
                throw new InvalidOperationException("Service name is required.");
            var markupVal = ServiceMarkupBox.Value;
            decimal? markup = !double.IsNaN(markupVal) && markupVal > 0 ? (decimal)markupVal : null;
            int? minutes = !double.IsNaN(ServiceMinutesBox.Value) ? (int)ServiceMinutesBox.Value : null;
            int? warranty = !double.IsNaN(ServiceWarrantyBox.Value) ? (int)ServiceWarrantyBox.Value : null;
            var saved = await api.PostAsync<UpsertCatalogueServiceRequest, CatalogueServiceDto>(
                "api/catalogue/services",
                new UpsertCatalogueServiceRequest(
                    _editingServiceId, name, ServiceCategoryBox.Text, ServiceCustomerDescBox.Text,
                    ReadMoney(ServiceLabourBox, 0m), markup, ServiceActiveCheck.IsChecked != false, 0,
                    string.IsNullOrWhiteSpace(ServiceCodeBox.Text) ? null : ServiceCodeBox.Text.Trim(),
                    ServiceSubcategoryBox.Text, null, null, null,
                    ReadMoney(ServiceFeeBox, 0m), minutes, null, null,
                    ServicePartsRequiredCheck.IsChecked == true,
                    ServiceSerialRequiredCheck.IsChecked == true,
                    warranty, ServiceTechNotesBox.Text, ServiceCustomerDescBox.Text));
            ServicesStatusText.Text = $"Saved “{saved.Name}” ({saved.Code}).";
            await LoadServicesAsync();
        }
        catch (Exception ex)
        {
            ServicesStatusText.Text = string.Empty;
            ServicesErrorText.Text = $"Save failed: {ex.Message}";
        }
    }

    private async void DeleteService_Click(object sender, RoutedEventArgs e)
    {
        if (_editingServiceId is not Guid id)
        {
            ServicesErrorText.Text = "Select a service first.";
            return;
        }
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            await api.DeleteAsync($"api/catalogue/services/{id}");
            ClearServiceForm_Click(sender, e);
            await LoadServicesAsync();
            ServicesStatusText.Text = "Service disabled/deleted.";
        }
        catch (Exception ex)
        {
            ServicesErrorText.Text = $"Delete failed: {ex.Message}";
        }
    }

    private sealed record CatalogueServiceListItem(CatalogueServiceDto Service, string Label)
    {
        public override string ToString() => Label;
    }

    private async Task LoadTaxAsync()
    {
        TaxErrorText.Text = string.Empty;
        TaxStatusText.Text = "Loading tax settings…";
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            _business = await api.GetAsync<BusinessProfileDto>("api/settings/business");
            TaxEnabledCheck.IsChecked = _business.GstRegistered;
            TaxRateBox.Value = (double)_business.GstRate;
            TaxInclusiveCheck.IsChecked = _business.GstInclusive;
            CurrencyBox.Text = _business.Currency;
            TaxStatusText.Text =
                $"Loaded from server — tax {(_business.GstRegistered ? "on" : "off")} at {_business.GstRate:P0} · {(_business.GstInclusive ? "inclusive" : "exclusive")} · {_business.Currency}.";
        }
        catch (Exception ex)
        {
            TaxStatusText.Text = string.Empty;
            TaxErrorText.Text = ex.Message;
        }
    }

    private async Task LoadPosAsync()
    {
        PosErrorText.Text = string.Empty;
        PosStatusText.Text = "Loading POS settings…";
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var pos = await api.GetAsync<PosSettingsDto>("api/settings/pos");
            PosEnabledToggle.IsOn = pos.Enabled;
            SelectComboString(PosProviderCombo, pos.Provider);
            PosMerchantIdBox.Text = pos.MerchantId ?? string.Empty;
            PosTerminalIdBox.Text = pos.TerminalId ?? string.Empty;
            PosLocationIdBox.Text = pos.ProviderLocationId ?? string.Empty;
            PosApiKeyBox.Password = string.Empty;
            PosClearApiKeyCheck.IsChecked = false;
            PosNotesBox.Text = pos.ConnectionNotes ?? string.Empty;
            ApplyPosDiscountPresetBoxes(pos.DiscountPresets);
            PosStatusText.Text = pos.Enabled
                ? $"POS enabled · provider {pos.Provider}" + (pos.ApiKeyConfigured ? " · API key stored" : " · no API key")
                : "POS disabled — enable to show the register in the sidebar.";

            try
            {
                var providers = await api.GetAsync<IReadOnlyList<PosProviderInfoDto>>("api/pos/providers");
                PosProvidersList.ItemsSource = providers;
                PosProvidersHintText.Text = "Supported AU EFTPOS / card brands. Full setup steps are in docs/POS_EFTPOS.md.";
            }
            catch
            {
                PosProvidersHintText.Text = "Enable POS and ensure you have pos.view to load the brand guide, or read docs/POS_EFTPOS.md.";
            }

            var modules = await api.GetAsync<IReadOnlyList<ModuleDto>>("api/settings/modules");
            _moduleToggles.Clear();
            foreach (var m in modules.Where(m => m.Key is not ("settings" or "notifications")))
            {
                _moduleToggles.Add(new ModuleToggleItem
                {
                    Key = m.Key,
                    Title = m.Title,
                    IsChecked = m.Visible
                });
            }
            ModulesList.ItemsSource = _moduleToggles;
        }
        catch (Exception ex)
        {
            PosStatusText.Text = string.Empty;
            PosErrorText.Text = ex.Message;
        }
    }

    private async void SavePos_Click(object sender, RoutedEventArgs e)
    {
        PosErrorText.Text = string.Empty;
        PosStatusText.Text = "Saving POS settings…";
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var provider = (PosProviderCombo.SelectedItem as string) ?? "None";
            var request = new UpdatePosSettingsRequest(
                PosEnabledToggle.IsOn,
                provider,
                NullIfBlank(PosMerchantIdBox.Text),
                NullIfBlank(PosTerminalIdBox.Text),
                NullIfBlank(PosLocationIdBox.Text),
                string.IsNullOrWhiteSpace(PosApiKeyBox.Password) ? null : PosApiKeyBox.Password,
                PosClearApiKeyCheck.IsChecked == true,
                NullIfBlank(PosNotesBox.Text),
                BuildPosDiscountPresetsFromBoxes());
            var saved = await api.PutAsync<UpdatePosSettingsRequest, PosSettingsDto>("api/settings/pos", request);
            await LoadPosAsync();
            PosStatusText.Text = saved.Enabled
                ? $"Saved — POS on · {saved.Provider}. Reload the shell (or sign out/in) to refresh the sidebar."
                : "Saved — POS disabled. Sidebar entry hidden after reload.";
        }
        catch (Exception ex)
        {
            PosStatusText.Text = string.Empty;
            PosErrorText.Text = ex.Message;
        }
    }

    private async void SaveModules_Click(object sender, RoutedEventArgs e)
    {
        PosErrorText.Text = string.Empty;
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var map = _moduleToggles.ToDictionary(m => m.Key, m => m.IsChecked, StringComparer.OrdinalIgnoreCase);
            await api.PutAsync<UpdateModuleVisibilityRequest, IReadOnlyList<ModuleDto>>(
                "api/settings/modules", new UpdateModuleVisibilityRequest(map));
            await LoadPosAsync();
            PosStatusText.Text = "Module visibility saved. Reload the shell to refresh the sidebar.";
        }
        catch (Exception ex)
        {
            PosErrorText.Text = ex.Message;
        }
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private void ApplyPosDiscountPresetBoxes(IReadOnlyList<PosDiscountPresetDto>? presets)
    {
        decimal Pct(string key, decimal fallback)
        {
            var match = presets?.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            return match?.Percent ?? fallback;
        }
        PosDiscountStaffBox.Value = (double)Pct("staff", 10m);
        PosDiscountFamilyBox.Value = (double)Pct("family_friends", 15m);
        PosDiscountLoyaltyBox.Value = (double)Pct("loyalty", 5m);
        PosDiscountOtherBox.Value = (double)Pct("other", 0m);
    }

    private IReadOnlyList<PosDiscountPresetDto> BuildPosDiscountPresetsFromBoxes() =>
    [
        new("staff", "Staff", ReadMoney(PosDiscountStaffBox, 10m), true),
        new("family_friends", "Family & Friends", ReadMoney(PosDiscountFamilyBox, 15m), true),
        new("loyalty", "Loyalty", ReadMoney(PosDiscountLoyaltyBox, 5m), true),
        new("other", "Other (custom %)", ReadMoney(PosDiscountOtherBox, 0m), true)
    ];

    private async void SaveTax_Click(object sender, RoutedEventArgs e)
    {
        TaxErrorText.Text = string.Empty;
        TaxStatusText.Text = "Saving tax settings…";
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var current = await api.GetAsync<BusinessProfileDto>("api/settings/business");
            var updated = current with
            {
                GstRegistered = TaxEnabledCheck.IsChecked == true,
                GstRate = ReadMoney(TaxRateBox, current.GstRate),
                GstInclusive = TaxInclusiveCheck.IsChecked == true,
                Currency = string.IsNullOrWhiteSpace(CurrencyBox.Text) ? current.Currency : CurrencyBox.Text.Trim()
            };
            _business = await api.PutAsync<BusinessProfileDto, BusinessProfileDto>("api/settings/business", updated);
            await LoadTaxAsync();
            // Confirm pricing mirror picked up the same tax (server UpdateBusiness syncs pricing.settings).
            try
            {
                var pricing = await api.GetAsync<PricingSettingsDto>("api/pricing/settings");
                if (pricing.Tax is { } tax &&
                    (tax.Enabled != _business!.GstRegistered || tax.Rate != _business.GstRate || tax.Inclusive != _business.GstInclusive))
                {
                    TaxStatusText.Text =
                        $"Tax saved on business profile, but pricing mirror differs (pricing tax {(tax.Enabled ? "on" : "off")} @ {tax.Rate:P0}).";
                }
                else
                {
                    TaxStatusText.Text =
                        $"Saved and verified — tax {(_business!.GstRegistered ? "on" : "off")} at {_business.GstRate:P0} · pricing mirror OK.";
                }
            }
            catch
            {
                TaxStatusText.Text =
                    $"Saved business tax {(_business!.GstRegistered ? "on" : "off")} at {_business.GstRate:P0} (could not verify pricing mirror).";
            }
            TaxErrorText.Text = string.Empty;
        }
        catch (Exception ex)
        {
            TaxStatusText.Text = string.Empty;
            TaxErrorText.Text = $"Save failed: {ex.Message}";
        }
    }

    private async void UsersRefresh_Click(object sender, RoutedEventArgs e) => await RefreshUsersUiAsync();

    private async Task RefreshUsersUiAsync()
    {
        UsersLoadingRing.IsActive = true;
        UsersErrorText.Text = string.Empty;
        RolesHintText.Text = string.Empty;
        try
        {
            await Users.LoadCommand.ExecuteAsync(null);
            UsersList.ItemsSource = Users.Users;
            NewRoleCombo.ItemsSource = Users.Roles;
            EditRoleCombo.ItemsSource = Users.Roles;
            if (Users.NewRole is not null)
                NewRoleCombo.SelectedItem = Users.Roles.FirstOrDefault(r => r.Key == Users.NewRole.Key);
            else if (NewRoleCombo.SelectedItem is null && Users.Roles.Count > 0)
                NewRoleCombo.SelectedItem = Users.Roles[0];

            RolesHintText.Text = Users.Roles.Count == 0
                ? "Role list empty — update/restart server (GET /api/roles) and confirm staff.view permission."
                : string.Join(" · ", Users.Roles.Select(r => r.DisplayLabel));

            RolesList.ItemsSource = Users.AllRoles;
            PermissionsList.ItemsSource = Users.PermissionToggles;
            RolesStatusText.Text = Users.RolesStatus ?? string.Empty;
            RolesManageErrorText.Text = Users.RolesError ?? string.Empty;

            UsersStatusText.Text = Users.Status ?? (Users.Users.Count == 0 ? "No staff yet." : $"{Users.Users.Count} account(s)");
            if (!string.IsNullOrWhiteSpace(Users.Error))
                UsersErrorText.Text = Users.Error;
        }
        finally
        {
            UsersLoadingRing.IsActive = false;
        }
    }

    private void UsersList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        Users.SelectedUser = UsersList.SelectedItem as StaffUserDto;
        if (Users.SelectedUser is null)
        {
            EditUserPanel.Visibility = Visibility.Collapsed;
            return;
        }

        EditUserPanel.Visibility = Visibility.Visible;
        EditRoleCombo.SelectedItem = Users.Roles.FirstOrDefault(r => r.Key == Users.SelectedUser.RoleKey);
        EditStatusCombo.SelectedItem = Users.SelectedUser.Status;
    }

    private async void CreateUser_Click(object sender, RoutedEventArgs e)
    {
        Users.NewDisplayName = NewDisplayNameBox.Text ?? string.Empty;
        Users.NewEmail = NewEmailBox.Text ?? string.Empty;
        Users.NewPassword = NewPasswordBox.Password ?? string.Empty;
        Users.NewPhone = NewPhoneBox.Text ?? string.Empty;
        Users.NewRole = NewRoleCombo.SelectedItem as RoleOption;
        CreateUserButton.IsEnabled = false;
        try
        {
            await Users.CreateCommand.ExecuteAsync(null);
            if (string.IsNullOrWhiteSpace(Users.Error))
            {
                NewDisplayNameBox.Text = string.Empty;
                NewEmailBox.Text = string.Empty;
                NewPasswordBox.Password = string.Empty;
                NewPhoneBox.Text = string.Empty;
            }
            await RefreshUsersUiAsync();
            UsersStatusText.Text = Users.Status ?? UsersStatusText.Text;
            if (!string.IsNullOrWhiteSpace(Users.Error))
                UsersErrorText.Text = Users.Error;
        }
        finally
        {
            CreateUserButton.IsEnabled = true;
        }
    }

    private async void SaveUser_Click(object sender, RoutedEventArgs e)
    {
        if (Users.SelectedUser is null) return;
        Users.EditRole = EditRoleCombo.SelectedItem as RoleOption;
        Users.EditStatus = EditStatusCombo.SelectedItem as string ?? "Active";
        await Users.SaveSelectedCommand.ExecuteAsync(null);
        await RefreshUsersUiAsync();
        UsersStatusText.Text = Users.Status ?? UsersStatusText.Text;
        if (!string.IsNullOrWhiteSpace(Users.Error))
            UsersErrorText.Text = Users.Error;
    }

    private async void ResetUserPassword_Click(object sender, RoutedEventArgs e)
    {
        if (Users.SelectedUser is null) return;
        UsersErrorText.Text = string.Empty;

        var newBox = new PasswordBox { Header = "New password (min 10, upper/lower/digit)", Width = 320 };
        var confirmBox = new PasswordBox { Header = "Confirm new password", Width = 320 };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(new TextBlock
        {
            Text = $"Set a new password for {Users.SelectedUser.DisplayName} ({Users.SelectedUser.Email}).",
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(newBox);
        panel.Children.Add(confirmBox);

        var dialog = new ContentDialog
        {
            Title = "Reset password",
            Content = panel,
            PrimaryButtonText = "Reset",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        var pwd = newBox.Password ?? string.Empty;
        var confirm = confirmBox.Password ?? string.Empty;
        if (!string.Equals(pwd, confirm, StringComparison.Ordinal))
        {
            UsersErrorText.Text = "New password and confirmation do not match.";
            return;
        }

        await Users.ResetPasswordCommand.ExecuteAsync(pwd);
        UsersStatusText.Text = Users.Status ?? UsersStatusText.Text;
        if (!string.IsNullOrWhiteSpace(Users.Error))
            UsersErrorText.Text = Users.Error;
    }

    private async void ChangeOwnPassword_Click(object sender, RoutedEventArgs e)
    {
        ChangePasswordErrorText.Text = string.Empty;
        ChangePasswordStatusText.Text = string.Empty;

        var currentBox = new PasswordBox { Header = "Current password", Width = 320 };
        var newBox = new PasswordBox { Header = "New password (min 10, upper/lower/digit)", Width = 320 };
        var confirmBox = new PasswordBox { Header = "Confirm new password", Width = 320 };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(currentBox);
        panel.Children.Add(newBox);
        panel.Children.Add(confirmBox);

        var dialog = new ContentDialog
        {
            Title = "Change password",
            Content = panel,
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        var current = currentBox.Password ?? string.Empty;
        var pwd = newBox.Password ?? string.Empty;
        var confirm = confirmBox.Password ?? string.Empty;
        if (!string.Equals(pwd, confirm, StringComparison.Ordinal))
        {
            ChangePasswordErrorText.Text = "New password and confirmation do not match.";
            return;
        }

        await Users.ChangeOwnPasswordAsync(current, pwd);
        if (!string.IsNullOrWhiteSpace(Users.Error))
            ChangePasswordErrorText.Text = Users.Error;
        else
            ChangePasswordStatusText.Text = Users.Status ?? "Password changed.";
    }

    private async void ResetPin_Click(object sender, RoutedEventArgs e)
    {
        PinStatusText.Text = string.Empty;
        ChangePasswordErrorText.Text = string.Empty;

        var pinBox = new PasswordBox { Header = "New PIN (4–8 digits)", Width = 280 };
        var confirmBox = new PasswordBox { Header = "Confirm PIN", Width = 280 };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(new TextBlock
        {
            Text = "Sets or replaces the workshop PIN used on the login keypad. Existing installs that never had a PIN can add one here.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.75,
            MaxWidth = 320
        });
        panel.Children.Add(pinBox);
        panel.Children.Add(confirmBox);

        var dialog = new ContentDialog
        {
            Title = "Set / reset PIN",
            Content = panel,
            PrimaryButtonText = "Save PIN",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        var pin = pinBox.Password ?? string.Empty;
        var confirm = confirmBox.Password ?? string.Empty;
        if (!string.Equals(pin, confirm, StringComparison.Ordinal))
        {
            ChangePasswordErrorText.Text = "PIN and confirmation do not match.";
            return;
        }

        if (pin.Length is < 4 or > 8 || !pin.All(char.IsDigit))
        {
            ChangePasswordErrorText.Text = "PIN must be 4–8 digits.";
            return;
        }

        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            await api.SetPinAsync(pin);
            PinStatusText.Text = "PIN saved. You can use it on the login keypad.";
        }
        catch (Exception ex)
        {
            ChangePasswordErrorText.Text = ex.Message;
        }
    }

    private async void ClearPin_Click(object sender, RoutedEventArgs e)
    {
        PinStatusText.Text = string.Empty;
        ChangePasswordErrorText.Text = string.Empty;

        var dialog = new ContentDialog
        {
            Title = "Clear workshop PIN?",
            Content = "PIN login will stop working until you set a new PIN. Password sign-in still works.",
            PrimaryButtonText = "Clear PIN",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            await api.SetPinAsync(null);
            PinStatusText.Text = "PIN cleared. Use email and password to sign in.";
        }
        catch (Exception ex)
        {
            ChangePasswordErrorText.Text = ex.Message;
        }
    }

    private void RolesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        Users.SelectedRole = RolesList.SelectedItem as RoleOption;
        if (Users.SelectedRole is null) return;
        RoleNameBox.Text = Users.RoleName;
        RoleKeyBox.Text = Users.RoleKey;
        RoleKeyBox.IsEnabled = false;
        RoleDescriptionBox.Text = Users.RoleDescription;
    }

    private void NewRole_Click(object sender, RoutedEventArgs e)
    {
        RolesList.SelectedItem = null;
        Users.NewRoleDraftCommand.Execute(null);
        RoleNameBox.Text = string.Empty;
        RoleKeyBox.Text = string.Empty;
        RoleKeyBox.IsEnabled = true;
        RoleDescriptionBox.Text = string.Empty;
        RolesStatusText.Text = Users.RolesStatus ?? string.Empty;
        RolesManageErrorText.Text = string.Empty;
    }

    private async void SaveRole_Click(object sender, RoutedEventArgs e)
    {
        Users.RoleName = RoleNameBox.Text ?? string.Empty;
        Users.RoleKey = RoleKeyBox.Text ?? string.Empty;
        Users.RoleDescription = RoleDescriptionBox.Text ?? string.Empty;
        await Users.SaveRoleCommand.ExecuteAsync(null);
        await RefreshUsersUiAsync();
        RolesStatusText.Text = Users.RolesStatus ?? RolesStatusText.Text;
        if (!string.IsNullOrWhiteSpace(Users.RolesError))
            RolesManageErrorText.Text = Users.RolesError;
    }

    private async void CheckHealth_Click(object sender, RoutedEventArgs e) => await CheckHealthAsync();

    private async Task CheckHealthAsync()
    {
        HealthErrorText.Text = string.Empty;
        HealthStrengthText.Text = "Checking…";
        HealthDetailText.Text = string.Empty;
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var sw = Stopwatch.StartNew();
            var health = await api.HealthAsync(timeout: TimeSpan.FromSeconds(8));
            sw.Stop();
            var ms = sw.ElapsedMilliseconds;

            // Strength: lower latency + healthy DB = stronger signal (0–100).
            var strength = 100;
            if (!health.Database) strength -= 40;
            if (!string.Equals(health.Status, "Healthy", StringComparison.OrdinalIgnoreCase)) strength -= 20;
            if (ms > 150) strength -= 10;
            if (ms > 400) strength -= 15;
            if (ms > 1000) strength -= 20;
            if (ms > 2500) strength -= 15;
            strength = Math.Clamp(strength, 5, 100);
            HealthStrengthBar.Value = strength;

            var label = strength >= 80 ? "Strong" : strength >= 55 ? "OK" : strength >= 30 ? "Weak" : "Poor";
            HealthStrengthText.Text = $"API strength: {label} ({strength}/100) · {ms} ms";

            SystemInfoDto? info = null;
            try { info = await api.GetAsync<SystemInfoDto>("api/system/info"); } catch { /* older servers */ }

            var version = info?.ApiVersion ?? health.ApiVersion;
            var minClient = info?.ClientMinVersion ?? health.ClientMinVersion ?? "?";
            HealthDetailText.Text =
                $"Status {health.Status} · API {version} · DB {(health.Database ? "ok" : "down")} · " +
                $"client min {minClient} · server UTC {health.ServerTimeUtc:u}" +
                (info is null ? "\n(system/info unavailable — server may need update)" : "") +
                (info?.RestartAllowed == true ? "\nHTTP restart enabled (ALLOW_PROCESS_RESTART)." : "\nHTTP restart disabled — use the copyable commands below.") +
                (info?.CanRestart == true ? "\nYour account may restart the server." : "\nRestart from the app requires Owner or Administrator.");

            if (info?.UpdateCommands is { Count: > 0 })
            {
                RestartCommandsBox.Text = string.Join("\n",
                    info.RestartCommands.Concat(info.UpdateCommands).Distinct());
            }
        }
        catch (Exception ex)
        {
            HealthStrengthBar.Value = 0;
            HealthStrengthText.Text = "API strength: unreachable";
            HealthErrorText.Text = FormatPricingError(ex.Message);
        }
    }

    private void ApplyRoleVisibility()
    {
        var session = App.Services.GetRequiredService<AuthSession>();
        var user = session.User;
        bool Has(string key) =>
            user is not null &&
            (user.IsOwner || user.Permissions.Any(p => string.Equals(p, key, StringComparison.OrdinalIgnoreCase)));

        var canRestart = user is not null &&
            (user.IsOwner
             || string.Equals(user.RoleKey, "owner", StringComparison.OrdinalIgnoreCase)
             || string.Equals(user.RoleKey, "administrator", StringComparison.OrdinalIgnoreCase));

        RestartServerBtn.Visibility = canRestart ? Visibility.Visible : Visibility.Collapsed;
        RestartOwnerHint.Visibility = canRestart ? Visibility.Collapsed : Visibility.Visible;

        var isOwner = user is not null &&
            (user.IsOwner || string.Equals(user.RoleKey, "owner", StringComparison.OrdinalIgnoreCase));
        OwnerWipePanel.Visibility = isOwner ? Visibility.Visible : Visibility.Collapsed;
        // Ideas backlog is noise for day-to-day shop use — hide it.
        LabPivot.Visibility = Visibility.Collapsed;
        RegeneratePairingBtn.Visibility = Has("settings.manage") ? Visibility.Visible : Visibility.Collapsed;

        PricingPivot.Visibility = Has("pricing.view") || Has("pricing.edit_settings") ? Visibility.Visible : Visibility.Collapsed;
        PromosPivot.Visibility = Has("settings.manage") ? Visibility.Visible : Visibility.Collapsed;
        OfferedPivot.Visibility = Has("settings.manage") ? Visibility.Visible : Visibility.Collapsed;
        ServicesPivot.Visibility = Has("pricing.manage_catalogue") || Has("pricing.view") ? Visibility.Visible : Visibility.Collapsed;
        TaxPivot.Visibility = Has("settings.manage") || Has("settings.view") ? Visibility.Visible : Visibility.Collapsed;
        PosPivot.Visibility = Has("pos.manage") || Has("pos.view") ? Visibility.Visible : Visibility.Collapsed;
        IntegrationsPivot.Visibility = Has("integrations.manage") || Has("settings.manage") ? Visibility.Visible : Visibility.Collapsed;
        UsersPivot.Visibility = Has("staff.view") || Has("roles.manage") ? Visibility.Visible : Visibility.Collapsed;
        BackupsPivot.Visibility = Has("backups.manage") ? Visibility.Visible : Visibility.Collapsed;
        PrintersPivot.Visibility = Has("settings.view") || Has("settings.manage") || Has("integrations.manage")
            ? Visibility.Visible : Visibility.Collapsed;
        AuditPivot.Visibility = Has("audit.view") ? Visibility.Visible : Visibility.Collapsed;
        SitesPivot.Visibility = Has("settings.view") || Has("settings.manage") || Has("inventory.view")
            ? Visibility.Visible : Visibility.Collapsed;
        ConnectionPivot.Visibility = Has("settings.view") || Has("settings.manage") || canRestart
            ? Visibility.Visible
            : Visibility.Collapsed;

        // Device ID is specialist tooling — keep for full shop owners only via slim pass.
        DeviceIdPivot.Visibility = Has("settings.manage") || Has("integrations.manage")
            ? Visibility.Visible
            : Visibility.Collapsed;

        ApplySettingsSlim();
    }

    /// <summary>
    /// Home / side-hustle: Shop, Money, Tax, Backups, Server, Ideas only.
    /// Full shop keeps role-based tabs.
    /// </summary>
    private void ApplySettingsSlim()
    {
        var home = _workshopStyle is not null && WorkshopStyles.IsHome(_workshopStyle.Style);

        SettingsSubtitleText.Text = home
            ? "Shop look, money, backups, and server."
            : "Shop, money, staff, integrations, backups, and server.";

        AdvancedPricingPanel.Visibility = home ? Visibility.Collapsed : Visibility.Visible;
        BackupsRestoreTestBtn.Visibility = home ? Visibility.Collapsed : Visibility.Visible;
        AdvancedConnectionPanel.Visibility = home ? Visibility.Collapsed : Visibility.Visible;

        if (!home)
            return;

        // Drop bench-noise tabs for a one-person shop.
        ServicesPivot.Visibility = Visibility.Collapsed;
        PosPivot.Visibility = Visibility.Collapsed;
        IntegrationsPivot.Visibility = Visibility.Collapsed;
        DeviceIdPivot.Visibility = Visibility.Collapsed;
        UsersPivot.Visibility = Visibility.Collapsed;
        PrintersPivot.Visibility = Visibility.Collapsed;
        AuditPivot.Visibility = Visibility.Collapsed;
        SitesPivot.Visibility = Visibility.Collapsed;
        LabPivot.Visibility = Visibility.Collapsed;
        BeginnerTipsToggle.Visibility = Visibility.Collapsed;
    }

    private async void RefreshCredentials_Click(object sender, RoutedEventArgs e) => await LoadCredentialsAsync();

    private async Task LoadCredentialsAsync()
    {
        CredErrorText.Text = string.Empty;
        CredStatusText.Text = "Loading API credentials…";
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            _providers = await api.GetAsync<IReadOnlyList<IntegrationProviderInfoDto>>("api/integrations/credentials/providers");
            var list = await api.GetAsync<IReadOnlyList<IntegrationCredentialDto>>("api/integrations/credentials");
            CredentialsList.ItemsSource = list;
            CredStatusText.Text = $"{list.Count} integration(s). Secrets are never returned by the API.";
        }
        catch (Exception ex)
        {
            CredErrorText.Text = ex.Message;
            CredStatusText.Text = string.Empty;
        }
    }

    private void CredentialsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selectedCredential = CredentialsList.SelectedItem as IntegrationCredentialDto;
        if (_selectedCredential is null)
        {
            CredEditorTitle.Text = "Select an integration";
            return;
        }

        CredEditorTitle.Text = _selectedCredential.DisplayName;
        CredEnabledToggle.IsOn = _selectedCredential.IsEnabled;
        CredPublicConfigBox.Text = _selectedCredential.PublicConfigJson ?? "";
        CredSecret1Box.Password = "";
        CredSecret2Box.Password = "";
        CredClearSecretsCheck.IsChecked = false;
        var provider = _providers.FirstOrDefault(p =>
            string.Equals(p.ProviderKey, _selectedCredential.ProviderKey, StringComparison.OrdinalIgnoreCase));
        var fields = provider?.SecretFieldNames ?? Array.Empty<string>();
        CredSecret1Box.Header = fields.Count > 0
            ? $"{fields[0]} (leave blank to keep existing)"
            : "Secret field 1 (leave blank to keep)";
        CredSecret2Box.Header = fields.Count > 1
            ? $"{fields[1]} (leave blank to keep existing)"
            : "Secret field 2 (optional)";
        CredSecret2Box.Visibility = fields.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        CredFieldsHint.Text = _selectedCredential.HasSecret
            ? $"Configured · hint {_selectedCredential.SecretHint} · status {_selectedCredential.ConnectionStatus}"
              + (_selectedCredential.LastError is null ? "" : $" · last error: {_selectedCredential.LastError}")
            : "No secret stored yet.";
    }

    private async void SaveCredential_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedCredential is null) return;
        CredErrorText.Text = string.Empty;
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var provider = _providers.FirstOrDefault(p =>
                string.Equals(p.ProviderKey, _selectedCredential.ProviderKey, StringComparison.OrdinalIgnoreCase));
            var fields = provider?.SecretFieldNames ?? Array.Empty<string>();
            string? secretsJson = null;
            if (!string.IsNullOrWhiteSpace(CredSecret1Box.Password) || !string.IsNullOrWhiteSpace(CredSecret2Box.Password))
            {
                var map = new Dictionary<string, string>();
                if (fields.Count > 0 && !string.IsNullOrWhiteSpace(CredSecret1Box.Password))
                    map[fields[0]] = CredSecret1Box.Password;
                if (fields.Count > 1 && !string.IsNullOrWhiteSpace(CredSecret2Box.Password))
                    map[fields[1]] = CredSecret2Box.Password;
                if (fields.Count == 0 && !string.IsNullOrWhiteSpace(CredSecret1Box.Password))
                    map["apiKey"] = CredSecret1Box.Password;
                if (map.Count > 0)
                    secretsJson = System.Text.Json.JsonSerializer.Serialize(map);
            }

            var request = new UpsertIntegrationCredentialRequest(
                _selectedCredential.ProviderKey,
                _selectedCredential.DisplayName,
                CredEnabledToggle.IsOn,
                string.IsNullOrWhiteSpace(CredPublicConfigBox.Text) ? null : CredPublicConfigBox.Text.Trim(),
                secretsJson,
                CredClearSecretsCheck.IsChecked == true);

            await api.PutAsync<UpsertIntegrationCredentialRequest, IntegrationCredentialDto>(
                "api/integrations/credentials", request);
            CredStatusText.Text = "Saved on server.";
            CredSecret1Box.Password = "";
            CredSecret2Box.Password = "";
            CredClearSecretsCheck.IsChecked = false;
            await LoadCredentialsAsync();
        }
        catch (Exception ex)
        {
            CredErrorText.Text = ex.Message + " Your form values were not cleared.";
        }
    }

    private async void TestCredential_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedCredential is null) return;
        CredErrorText.Text = string.Empty;
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var result = await api.PostAsync<TestIntegrationCredentialResponse>(
                $"api/integrations/credentials/{Uri.EscapeDataString(_selectedCredential.ProviderKey)}/test");
            CredStatusText.Text = result.Success ? $"Test OK: {result.Message}" : $"Test failed: {result.Message}";
            await LoadCredentialsAsync();
        }
        catch (Exception ex)
        {
            CredErrorText.Text = ex.Message;
        }
    }

    private async void ReloadDeviceId_Click(object sender, RoutedEventArgs e) => await LoadDeviceIdAsync();

    private async Task LoadDeviceIdAsync()
    {
        DeviceIdErrorText.Text = string.Empty;
        DeviceIdStatusText.Text = "Loading Device ID settings…";
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var s = await api.GetAsync<DeviceIdentificationSettingsDto>("api/device-identification/settings");
            DeviceIdEnabledToggle.IsOn = s.Enabled;
            DeviceIdShowOnQuotesToggle.IsOn = s.ShowOnQuotes;
            DeviceIdBasicToggle.IsOn = s.BasicLookupEnabled;
            DeviceIdAdvancedToggle.IsOn = s.AdvancedLookupEnabled;
            DeviceIdCacheToggle.IsOn = s.CacheEnabled;
            DeviceIdCacheDaysBox.Text = s.CacheTtlDays.ToString();
            DeviceIdDailyLimitBox.Text = s.DailyLookupLimit.ToString();
            DeviceIdNotesBox.Text = s.Notes ?? string.Empty;
            DeviceIdApiKeyBox.Password = string.Empty;
            DeviceIdClearKeyCheck.IsChecked = false;
            if (!s.ApiKeyConfigured)
            {
                DeviceIdConfiguredText.Text = $"No API key stored · provider {s.Provider}";
                DeviceIdStatusText.Text = "Loaded Device ID settings. Paste your IMEI.info key and Save.";
            }
            else if (!s.ApiKeyDecryptable)
            {
                DeviceIdConfiguredText.Text =
                    $"API key stored but NOT decryptable · provider {s.Provider} · {s.LookupsToday} lookup(s) today";
                DeviceIdErrorText.Text =
                    "Re-paste the IMEI.info API key below and Save. The server encryption key likely changed after this key was stored " +
                    "(or restore Encryption__Key / set Encryption__PreviousKey in docker/.env).";
                DeviceIdStatusText.Text = "Device ID settings loaded — API key needs re-entry.";
            }
            else
            {
                DeviceIdConfiguredText.Text =
                    $"API key configured and decryptable · provider {s.Provider} · {s.LookupsToday} lookup(s) today";
                DeviceIdStatusText.Text = "Loaded Device ID settings.";
            }
        }
        catch (Exception ex)
        {
            DeviceIdErrorText.Text = ex.Message;
            DeviceIdStatusText.Text = string.Empty;
        }
    }

    private async void SaveDeviceId_Click(object sender, RoutedEventArgs e)
    {
        DeviceIdErrorText.Text = string.Empty;
        try
        {
            _ = int.TryParse(DeviceIdCacheDaysBox.Text, out var cacheDays);
            _ = int.TryParse(DeviceIdDailyLimitBox.Text, out var dailyLimit);
            var api = App.Services.GetRequiredService<ApiClient>();
            var saved = await api.PutAsync<UpdateDeviceIdentificationSettingsRequest, DeviceIdentificationSettingsDto>(
                "api/device-identification/settings",
                new UpdateDeviceIdentificationSettingsRequest(
                    DeviceIdEnabledToggle.IsOn,
                    "imei.info",
                    string.IsNullOrWhiteSpace(DeviceIdApiKeyBox.Password) ? null : DeviceIdApiKeyBox.Password,
                    DeviceIdClearKeyCheck.IsChecked == true,
                    DeviceIdBasicToggle.IsOn,
                    DeviceIdAdvancedToggle.IsOn,
                    0,
                    null,
                    DeviceIdCacheToggle.IsOn,
                    cacheDays <= 0 ? 90 : cacheDays,
                    dailyLimit < 0 ? 0 : dailyLimit,
                    null,
                    null,
                    string.IsNullOrWhiteSpace(DeviceIdNotesBox.Text) ? null : DeviceIdNotesBox.Text.Trim(),
                    DeviceIdShowOnQuotesToggle.IsOn));
            DeviceIdStatusText.Text = saved.ShowOnQuotes
                ? "Saved. IMEI lookup panel is shown on the quote builder."
                : "Saved. IMEI lookup panel is hidden on quotes.";
            DeviceIdApiKeyBox.Password = string.Empty;
            DeviceIdClearKeyCheck.IsChecked = false;
            await LoadDeviceIdAsync();
        }
        catch (Exception ex)
        {
            DeviceIdErrorText.Text = ex.Message;
        }
    }

    private async void TestDeviceId_Click(object sender, RoutedEventArgs e)
    {
        DeviceIdErrorText.Text = string.Empty;
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var result = await api.PostAsync<DeviceIdentificationTestResultDto>("api/device-identification/test");
            DeviceIdStatusText.Text = result.Success
                ? result.Message
                : $"Test failed: {result.Message}";
        }
        catch (Exception ex)
        {
            DeviceIdErrorText.Text = ex.Message;
        }
    }

    private async void RestartServer_Click(object sender, RoutedEventArgs e)
    {
        HealthErrorText.Text = string.Empty;
        var session = App.Services.GetRequiredService<AuthSession>();
        var user = session.User;
        var canRestart = user is not null &&
            (user.IsOwner
             || string.Equals(user.RoleKey, "owner", StringComparison.OrdinalIgnoreCase)
             || string.Equals(user.RoleKey, "administrator", StringComparison.OrdinalIgnoreCase));
        if (!canRestart)
        {
            HealthErrorText.Text = "Only Owner or Administrator can restart the server.";
            return;
        }

        var confirm = new ContentDialog
        {
            Title = "Restart server?",
            Content = "This restarts WorkshopOS API services. Clients may disconnect for a few seconds.",
            PrimaryButtonText = "Restart",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var result = await api.PostAsync<RestartResultDto>("api/system/restart");
            HealthDetailText.Text = result.Message;
            if (result.Commands is { Count: > 0 })
                RestartCommandsBox.Text = string.Join("\n", result.Commands);
            if (result.Restarted)
            {
                await Task.Delay(2500);
                await CheckHealthAsync();
            }
        }
        catch (Exception ex)
        {
            HealthErrorText.Text = FormatPricingError(ex.Message);
            RestartCommandsBox.Text =
                "cd ~/workshopos\n" +
                "git pull origin main\n" +
                "./scripts/restart-workshopos.sh --update\n" +
                "docker compose -f docker/docker-compose.yml up -d --build";
        }
    }

    private async void BackupsRefresh_Click(object sender, RoutedEventArgs e) => await RefreshBackupsUiAsync();

    private async void BackupsCreate_Click(object sender, RoutedEventArgs e)
    {
        await Backups.CreateCommand.ExecuteAsync(null);
        await RefreshBackupsUiAsync();
    }

    private async void BackupsRestoreTest_Click(object sender, RoutedEventArgs e)
    {
        await Backups.RestoreTestLatestCommand.ExecuteAsync(null);
        await RefreshBackupsUiAsync();
    }

    private async Task RefreshBackupsUiAsync()
    {
        BackupsErrorText.Text = string.Empty;
        await Backups.RefreshCommand.ExecuteAsync(null);
        BackupsList.ItemsSource = Backups.Lines;
        BackupsStatusText.Text = Backups.Status ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(Backups.Error))
            BackupsErrorText.Text = Backups.Error;
    }

    private async void PrintersRefresh_Click(object sender, RoutedEventArgs e) => await RefreshPrintersUiAsync();

    private async void PrintersSave_Click(object sender, RoutedEventArgs e)
    {
        Printers.Name = PrinterNameBox.Text ?? "Counter PDF";
        Printers.Kind = PrinterKindBox.Text ?? "PdfFallback";
        Printers.Connection = PrinterConnectionBox.Text ?? string.Empty;
        await Printers.SaveCommand.ExecuteAsync(null);
        await RefreshPrintersUiAsync();
    }

    private async Task RefreshPrintersUiAsync()
    {
        await Printers.RefreshCommand.ExecuteAsync(null);
        PrintersList.ItemsSource = Printers.Lines;
        IntegrationHealthList.ItemsSource = Printers.HealthLines;
        _printersLoaded = true;
    }

    private async void AuditRefresh_Click(object sender, RoutedEventArgs e) => await RefreshAuditUiAsync();

    private async Task RefreshAuditUiAsync()
    {
        AuditErrorText.Text = string.Empty;
        AuditLog.ActionFilter = AuditActionFilterBox.Text ?? string.Empty;
        await AuditLog.RefreshCommand.ExecuteAsync(null);
        AuditList.ItemsSource = AuditLog.Lines;
        AuditStatusText.Text = AuditLog.Status ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(AuditLog.Error))
            AuditErrorText.Text = AuditLog.Error;
    }

    private async void SitesRefresh_Click(object sender, RoutedEventArgs e) => await RefreshSitesUiAsync();

    private async void SitesSaveLocation_Click(object sender, RoutedEventArgs e)
    {
        Sites.Name = SiteNameBox.Text ?? string.Empty;
        Sites.Suburb = SiteSuburbBox.Text ?? string.Empty;
        Sites.State = string.IsNullOrWhiteSpace(SiteStateBox.Text) ? "QLD" : SiteStateBox.Text;
        await Sites.SaveLocationCommand.ExecuteAsync(null);
        SiteNameBox.Text = Sites.Name;
        SiteSuburbBox.Text = Sites.Suburb;
        SiteStateBox.Text = Sites.State;
        await RefreshSitesUiAsync();
    }

    private async void SitesSaveBin_Click(object sender, RoutedEventArgs e)
    {
        Sites.BinCode = BinCodeBox.Text ?? string.Empty;
        Sites.BinName = BinNameBox.Text ?? string.Empty;
        await Sites.SaveBinCommand.ExecuteAsync(null);
        BinCodeBox.Text = Sites.BinCode;
        BinNameBox.Text = Sites.BinName;
        await RefreshSitesUiAsync();
    }

    private async Task RefreshSitesUiAsync()
    {
        SitesErrorText.Text = string.Empty;
        await Sites.RefreshCommand.ExecuteAsync(null);
        SitesList.ItemsSource = Sites.Lines;
        BinsList.ItemsSource = Sites.BinLines;
        SitesStatusText.Text = Sites.Status ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(Sites.Error))
            SitesErrorText.Text = Sites.Error;
        _sitesLoaded = true;
    }

    private void OfflineQueueRefresh_Click(object sender, RoutedEventArgs e) => RefreshOfflineQueueStatus();

    private async void OfflineQueueFlush_Click(object sender, RoutedEventArgs e)
    {
        OfflineQueueErrorText.Text = string.Empty;
        OfflineQueueStatusText.Text = "Flushing offline queue…";
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var result = await api.FlushOfflineQueueAsync();
            OfflineQueueStatusText.Text = result;
        }
        catch (Exception ex)
        {
            OfflineQueueErrorText.Text = FormatPricingError(ex.Message);
            RefreshOfflineQueueStatus();
        }
    }

    private void RefreshOfflineQueueStatus()
    {
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var count = api.OfflineQueueCount;
            OfflineQueueStatusText.Text = count == 0
                ? "Offline queue is empty."
                : $"{count} mutation(s) waiting to sync.";
            OfflineQueueErrorText.Text = string.Empty;
        }
        catch (Exception ex)
        {
            OfflineQueueStatusText.Text = "Could not read offline queue.";
            OfflineQueueErrorText.Text = FormatPricingError(ex.Message);
        }
    }

    private void PopulateLabIdeas()
    {
        // Hidden in 1.2.44 — backlog ideas clutter Settings for shop use.
        LabIdeasPanel.Children.Clear();
        LabPivot.Visibility = Visibility.Collapsed;
    }

    private async void RefreshPairing_Click(object sender, RoutedEventArgs e) =>
        await RefreshPairingCodeAsync(silent: false);

    private async void RegeneratePairing_Click(object sender, RoutedEventArgs e)
    {
        PairingStatusText.Text = string.Empty;
        var confirm = new ContentDialog
        {
            Title = "New pairing code?",
            Content = "Old codes stop working. Other PCs will need the new code (or Find on this network).",
            PrimaryButtonText = "Generate new code",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var d = await api.PostAsync<DiscoveryDto>("api/discovery/regenerate-code");
            PairingCodeText.Text = d.PairingCode;
            PairingStatusText.Text = $"New code: {d.PairingCode}. Open http://<server>:5088/connect on another device if needed.";
        }
        catch (Exception ex)
        {
            PairingStatusText.Text = FormatPricingError(ex.Message);
        }
    }

    private async Task RefreshPairingCodeAsync(bool silent)
    {
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var d = await api.GetAsync<DiscoveryDto>("api/discovery");
            PairingCodeText.Text = d.PairingCode;
            if (!silent)
                PairingStatusText.Text = $"Current code: {d.PairingCode}";
        }
        catch (Exception ex)
        {
            PairingCodeText.Text = "—";
            if (!silent)
                PairingStatusText.Text = FormatPricingError(ex.Message);
        }
    }

    private void ChangeServer_Click(object sender, RoutedEventArgs e)
    {
        App.Services.GetRequiredService<IAppSettingsStore>().ClearConnection();
        if (App.MainWindowInstance is MainWindow window)
        {
            window.AppRootFrame.Navigate(typeof(ServerConnectPage), "Enter a new server URL or pairing code.");
            return;
        }

        Frame.Navigate(typeof(ServerConnectPage), "Enter a new server URL or pairing code.");
    }

    private async void FactoryWipe_Click(object sender, RoutedEventArgs e)
    {
        FactoryWipeStatusText.Text = string.Empty;
        var session = App.Services.GetRequiredService<AuthSession>();
        var user = session.User;
        var isOwner = user is not null &&
            (user.IsOwner || string.Equals(user.RoleKey, "owner", StringComparison.OrdinalIgnoreCase));
        if (!isOwner)
        {
            FactoryWipeStatusText.Text = "Only the shop owner can wipe the server.";
            return;
        }

        // Yes × 3 — deliberate friction so a mis-tap cannot wipe the shop.
        for (var step = 1; step <= 3; step++)
        {
            var prompt = step switch
            {
                1 => "This permanently deletes ALL shop data on the server (customers, repairs, invoices, users). Continue?",
                2 => "Second confirmation: there is no undo. Have you taken a backup if you need one?",
                _ => "Third confirmation: wipe the server and open the setup wizard on this PC?"
            };
            var dlg = new ContentDialog
            {
                Title = $"Wipe server? ({step}/3)",
                Content = prompt,
                PrimaryButtonText = "Yes",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot
            };
            if (await dlg.ShowAsync() != ContentDialogResult.Primary)
            {
                FactoryWipeStatusText.Text = "Wipe cancelled.";
                return;
            }
        }

        var phraseBox = new TextBox { Header = "Type WIPE", PlaceholderText = "WIPE" };
        var passwordBox = new PasswordBox { Header = "Owner password", Margin = new Thickness(0, 12, 0, 0) };
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(new TextBlock
        {
            Text = "Final step — type WIPE and enter your owner password.",
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(phraseBox);
        stack.Children.Add(passwordBox);

        var final = new ContentDialog
        {
            Title = "Confirm wipe",
            Content = stack,
            PrimaryButtonText = "Wipe server",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await final.ShowAsync() != ContentDialogResult.Primary)
        {
            FactoryWipeStatusText.Text = "Wipe cancelled.";
            return;
        }

        if (!string.Equals(phraseBox.Text?.Trim(), "WIPE", StringComparison.OrdinalIgnoreCase))
        {
            FactoryWipeStatusText.Text = "Wipe cancelled — you must type WIPE.";
            return;
        }

        if (string.IsNullOrEmpty(passwordBox.Password))
        {
            FactoryWipeStatusText.Text = "Wipe cancelled — password required.";
            return;
        }

        try
        {
            FactoryWipeStatusText.Text = "Wiping server…";
            var api = App.Services.GetRequiredService<ApiClient>();
            var result = await api.FactoryWipeAsync(3, phraseBox.Text.Trim(), passwordBox.Password);
            var settings = App.Services.GetRequiredService<IAppSettingsStore>();
            settings.ClearTokens();
            session.User = null;
            FactoryWipeStatusText.Text = $"{result.Message} New pairing code: {result.PairingCode}";

            // Keep ServerUrl — jump straight into setup on the same server.
            if (App.MainWindowInstance is MainWindow window)
            {
                window.AppRootFrame.Navigate(typeof(SetupPage));
                return;
            }

            Frame.Navigate(typeof(SetupPage));
        }
        catch (Exception ex)
        {
            FactoryWipeStatusText.Text = FormatPricingError(ex.Message);
        }
    }

    private async Task LoadPromosAsync()
    {
        PromoErrorText.Text = string.Empty;
        PromoStatusText.Text = "Loading promo codes…";
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var list = await api.GetAsync<PromoCodeDto[]>("api/promos");
            _promoCodes.Clear();
            _promoCodes.AddRange(list);
            BindPromoList();
            PromoStatusText.Text = _promoCodes.Count == 0
                ? "No promo codes yet. Add one, then Save."
                : $"{_promoCodes.Count} promo code(s).";
        }
        catch (Exception ex)
        {
            PromoErrorText.Text = ex.Message;
            PromoStatusText.Text = string.Empty;
        }
    }

    private void BindPromoList()
    {
        _promoSelecting = true;
        PromoList.ItemsSource = _promoCodes.Select(PromoLabel).ToList();
        _promoSelecting = false;
    }

    private bool _promoSelecting;

    private static string PromoLabel(PromoCodeDto c)
    {
        var value = c.Kind == "Amount" ? $"${c.Value:0.00}" : $"{c.Value:0.##}%";
        var expiry = c.ExpiresAt is DateTimeOffset end
            ? end.ToOffset(TimeSpan.FromHours(10)).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
            : "no expiry";
        var uses = c.MaxUses is int max ? $"{c.Uses}/{max}" : $"{c.Uses} uses";
        var state = c.IsActive ? "on" : "off";
        return $"{c.Code} · {c.Name} · {value} · {c.AppliesTo} · {expiry} · {uses} · {state}";
    }

    private void PromoList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_promoSelecting) return;
        if (PromoList.SelectedIndex < 0 || PromoList.SelectedIndex >= _promoCodes.Count) return;
        var c = _promoCodes[PromoList.SelectedIndex];
        PromoCodeBox.Text = c.Code;
        PromoNameBox.Text = c.Name;
        PromoKindCombo.SelectedIndex = string.Equals(c.Kind, "Amount", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        PromoValueBox.Value = (double)c.Value;
        PromoAppliesCombo.SelectedIndex = c.AppliesTo switch
        {
            "Pos" => 1,
            "Repair" => 2,
            _ => 0
        };
        PromoMaxUsesBox.Value = c.MaxUses ?? 0;
        PromoStartsBox.Text = FormatShopDate(c.StartsAt);
        PromoExpiresBox.Text = FormatShopDate(c.ExpiresAt);
        PromoActiveCheck.IsChecked = c.IsActive;
    }

    private void PromoUpsert_Click(object sender, RoutedEventArgs e)
    {
        PromoErrorText.Text = string.Empty;
        try
        {
            var code = (PromoCodeBox.Text ?? string.Empty).Trim().ToUpperInvariant();
            if (code.Length < 2)
            {
                PromoErrorText.Text = "Enter a code of at least 2 characters.";
                return;
            }

            var kind = PromoKindCombo.SelectedItem as string ?? "Percent";
            var applies = PromoAppliesCombo.SelectedItem as string ?? "Both";
            int? max = double.IsNaN(PromoMaxUsesBox.Value) || PromoMaxUsesBox.Value <= 0
                ? null
                : (int)PromoMaxUsesBox.Value;
            var dto = new PromoCodeDto(
                Guid.Empty,
                code,
                string.IsNullOrWhiteSpace(PromoNameBox.Text) ? code : PromoNameBox.Text.Trim(),
                kind,
                (decimal)(double.IsNaN(PromoValueBox.Value) ? 0 : PromoValueBox.Value),
                applies,
                ParseShopDate(PromoStartsBox.Text, endOfDay: false),
                ParseShopDate(PromoExpiresBox.Text, endOfDay: true),
                max,
                0,
                PromoActiveCheck.IsChecked == true);

            var index = _promoCodes.FindIndex(c => string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
                _promoCodes[index] = dto with { Id = _promoCodes[index].Id, Uses = _promoCodes[index].Uses };
            else
                _promoCodes.Add(dto);
            BindPromoList();
            PromoStatusText.Text = "Updated in the list. Save promo codes to keep it.";
        }
        catch (Exception ex)
        {
            PromoErrorText.Text = ex.Message;
        }
    }

    private void PromoRemove_Click(object sender, RoutedEventArgs e)
    {
        var code = (PromoCodeBox.Text ?? string.Empty).Trim();
        var removed = _promoCodes.RemoveAll(c => string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase));
        if (removed == 0 && PromoList.SelectedIndex >= 0 && PromoList.SelectedIndex < _promoCodes.Count)
            _promoCodes.RemoveAt(PromoList.SelectedIndex);
        BindPromoList();
        PromoStatusText.Text = "Removed from the list. Save promo codes to keep it.";
    }

    private async void PromoSave_Click(object sender, RoutedEventArgs e)
    {
        PromoErrorText.Text = string.Empty;
        PromoStatusText.Text = "Saving…";
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var saved = await api.PutAsync<ReplacePromoCodesRequest, PromoCodeDto[]>(
                "api/promos", new ReplacePromoCodesRequest(_promoCodes));
            _promoCodes.Clear();
            _promoCodes.AddRange(saved);
            BindPromoList();
            PromoStatusText.Text = $"Saved {_promoCodes.Count} promo code(s).";
        }
        catch (Exception ex)
        {
            PromoErrorText.Text = ex.Message;
            PromoStatusText.Text = string.Empty;
        }
    }

    private static string FormatShopDate(DateTimeOffset? value) =>
        value is DateTimeOffset dto
            ? dto.ToOffset(TimeSpan.FromHours(10)).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
            : string.Empty;

    private static DateTimeOffset? ParseShopDate(string? text, bool endOfDay)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (!DateTime.TryParseExact(
                text.Trim(),
                new[] { "d/M/yyyy", "dd/MM/yyyy", "yyyy-MM-dd" },
                CultureInfo.GetCultureInfo("en-AU"),
                DateTimeStyles.None,
                out var date))
            throw new FormatException("Use dates as dd/MM/yyyy.");

        var local = endOfDay ? date.Date.AddHours(23).AddMinutes(59) : date.Date;
        return new DateTimeOffset(local, TimeSpan.FromHours(10));
    }

    private sealed class OfferServiceRow
    {
        public Guid Id { get; init; }
        public string Label { get; init; } = "";
    }

    private async Task LoadOfferedAsync()
    {
        OfferErrorText.Text = string.Empty;
        OfferStatusText.Text = "Loading…";
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            var services = await api.GetAsync<CatalogueServiceDto[]>("api/catalogue/services?activeOnly=true");
            _offerServices.Clear();
            foreach (var s in services.OrderBy(s => s.Name))
            {
                var fee = s.ServiceFee > 0 ? s.ServiceFee : s.DefaultLabourFee;
                var mins = s.EstimatedMinutes is int m ? $"{m} min" : "time not set";
                _offerServices.Add(new OfferServiceRow
                {
                    Id = s.Id,
                    Label = $"{s.Name} · ${fee:0.00} · {mins}"
                });
            }
            OfferServiceList.ItemsSource = _offerServices;
            _offered = await api.GetAsync<OfferedRepairsDto>("api/offered-repairs");
            BindOfferedPhones();
            OfferStatusText.Text = $"{_offered.Devices.Count} phone(s) saved. {_offerServices.Count} repairs in the catalogue.";
        }
        catch (Exception ex)
        {
            OfferErrorText.Text = ex.Message;
            OfferStatusText.Text = string.Empty;
        }
    }

    private void BindOfferedPhones()
    {
        OfferSavedList.ItemsSource = _offered.Devices
            .Select(d => $"{d.Brand} {d.Model} · {d.ServiceIds.Count} repair(s)")
            .ToList();
    }

    private void OfferSaved_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (OfferSavedList.SelectedIndex < 0 || OfferSavedList.SelectedIndex >= _offered.Devices.Count) return;
        var device = _offered.Devices[OfferSavedList.SelectedIndex];
        OfferBrandBox.Text = device.Brand;
        OfferModelBox.Text = device.Model;
        SelectOffered(device.ServiceIds);
    }

    private void OfferLoadPhone_Click(object sender, RoutedEventArgs e)
    {
        var device = FindOfferDevice();
        SelectOffered(device?.ServiceIds ?? Array.Empty<Guid>());
        OfferStatusText.Text = device is null
            ? "Nothing saved for that phone yet. Tick the repairs and save."
            : $"{device.ServiceIds.Count} repair(s) ticked for {device.Brand} {device.Model}.";
    }

    private OfferedDeviceDto? FindOfferDevice()
    {
        var brand = OfferBrandBox.Text?.Trim() ?? "";
        var model = OfferModelBox.Text?.Trim() ?? "";
        return _offered.Devices.FirstOrDefault(d =>
            string.Equals(d.Brand, brand, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(d.Model, model, StringComparison.OrdinalIgnoreCase));
    }

    private void SelectOffered(IReadOnlyList<Guid> ids)
    {
        OfferServiceList.SelectedItems.Clear();
        var set = ids.ToHashSet();
        foreach (var row in _offerServices)
        {
            if (set.Contains(row.Id))
                OfferServiceList.SelectedItems.Add(row);
        }
    }

    private async void OfferSave_Click(object sender, RoutedEventArgs e)
    {
        OfferErrorText.Text = string.Empty;
        var brand = OfferBrandBox.Text?.Trim() ?? "";
        var model = OfferModelBox.Text?.Trim() ?? "";
        if (brand.Length == 0 || model.Length == 0)
        {
            OfferErrorText.Text = "Enter a brand and a model.";
            return;
        }
        var ids = OfferServiceList.SelectedItems.OfType<OfferServiceRow>().Select(r => r.Id).Distinct().ToList();
        var devices = _offered.Devices
            .Where(d => !(string.Equals(d.Brand, brand, StringComparison.OrdinalIgnoreCase) &&
                          string.Equals(d.Model, model, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        devices.Add(new OfferedDeviceDto(brand, model, ids));
        try
        {
            var api = App.Services.GetRequiredService<ApiClient>();
            _offered = await api.PutAsync<OfferedRepairsDto, OfferedRepairsDto>("api/offered-repairs", new OfferedRepairsDto(devices));
            BindOfferedPhones();
            OfferStatusText.Text = $"Saved {ids.Count} repair(s) for {brand} {model}.";
        }
        catch (Exception ex)
        {
            OfferErrorText.Text = ex.Message;
        }
    }
}
