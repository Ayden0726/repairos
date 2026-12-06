using Microsoft.UI.Xaml;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.ViewModels;
using WorkshopOS.Client.Views;

namespace WorkshopOS.Client;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;
    private Window? _window;

    public App()
    {
        // Catch WinUI / WinRT cast crashes (e.g. ListView + string) so the process
        // does not flash a black window and exit with no message.
        UnhandledException += (_, e) =>
        {
            CrashLog.Write(e.Exception, "Application.UnhandledException");
            e.Handled = true;
            CrashLog.ShowFatal(
                "Workshop OS stopped",
                $"Workshop OS hit an error and recovered the process.\n\n{e.Exception.Message}\n\nDetails: {CrashLog.LogPath}",
                e.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            CrashLog.Write(e.ExceptionObject as Exception, "AppDomain.UnhandledException");
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            CrashLog.Write(e.Exception, "TaskScheduler.UnobservedTaskException");
            e.SetObserved();
        };

        try
        {
            InitializeComponent();
            WindowsNotify.EnsureIdentity();
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "App.InitializeComponent");
            CrashLog.ShowFatal("Workshop OS failed to start", $"{ex.Message}\n\nDetails: {CrashLog.LogPath}");
            throw;
        }

        var sc = new ServiceCollection();
        sc.AddSingleton<IAppSettingsStore, AppSettingsStore>();
        sc.AddSingleton<IThemeService, ThemeService>();
        sc.AddSingleton<IUiPreferencesService, UiPreferencesService>();
        sc.AddSingleton<IKeyboardShortcutsService, KeyboardShortcutsService>();
        sc.AddSingleton<OfflineQueueStore>();
        sc.AddSingleton<AuthSession>();
        sc.AddSingleton<NotificationCenter>();
        sc.AddSingleton<TrayIconService>();
        sc.AddSingleton<ApiClient>();
        sc.AddSingleton<PrintQueueWorker>();
        sc.AddTransient<ServerConnectViewModel>();
        sc.AddTransient<SetupViewModel>();
        sc.AddTransient<HelpViewModel>();
        sc.AddTransient<LoginViewModel>();
        sc.AddTransient<AccountSetupViewModel>();
        sc.AddTransient<EmployeesViewModel>();
        sc.AddTransient<ShellViewModel>();
        sc.AddTransient<HomeViewModel>();
        sc.AddTransient<PickupViewModel>();
        sc.AddTransient<PartsEtaViewModel>();
        sc.AddTransient<SuppliersViewModel>();
        sc.AddTransient<JobsViewModel>();
        sc.AddTransient<QuotesViewModel>();
        sc.AddTransient<JobDetailViewModel>();
        sc.AddTransient<QuoteBuilderViewModel>();
        sc.AddTransient<NewJobViewModel>();
        sc.AddTransient<CustomersViewModel>();
        sc.AddTransient<InventoryViewModel>();
        sc.AddTransient<RefurbViewModel>();
        sc.AddTransient<PosViewModel>();
        sc.AddTransient<SettingsViewModel>();
        sc.AddTransient<ProfileViewModel>();
        sc.AddTransient<QueueViewModel>();
        sc.AddTransient<BoardViewModel>();
        sc.AddTransient<BayMapViewModel>();
        sc.AddTransient<OwnerHubViewModel>();
        sc.AddTransient<ShiftViewModel>();
        sc.AddTransient<PrintCenterViewModel>();
        sc.AddTransient<CalendarViewModel>();
        sc.AddTransient<TechBoardViewModel>();
        sc.AddTransient<ServerConnectPage>();
        sc.AddTransient<SetupPage>();
        sc.AddTransient<LoginPage>();
        sc.AddTransient<AccountSetupPage>();
        sc.AddTransient<EmployeesPage>();
        sc.AddTransient<ShellPage>();
        sc.AddTransient<HomePage>();
        sc.AddTransient<PickupPage>();
        sc.AddTransient<PartsEtaPage>();
        sc.AddTransient<SuppliersPage>();
        sc.AddTransient<JobsPage>();
        sc.AddTransient<QuotesPage>();
        sc.AddTransient<QuoteBuilderPage>();
        sc.AddTransient<JobDetailPage>();
        sc.AddTransient<BenchJobSheetPage>();
        sc.AddTransient<NewJobPage>();
        sc.AddTransient<CustomersPage>();
        sc.AddTransient<InventoryPage>();
        sc.AddTransient<RefurbPage>();
        sc.AddTransient<PosPage>();
        sc.AddTransient<SettingsPage>();
        sc.AddTransient<ProfilePage>();
        sc.AddTransient<HelpPage>();
        sc.AddTransient<QueuePage>();
        sc.AddTransient<BoardPage>();
        sc.AddTransient<BayMapPage>();
        sc.AddTransient<OwnerHubPage>();
        sc.AddTransient<ShiftPage>();
        sc.AddTransient<PrintPage>();
        sc.AddTransient<CalendarPage>();
        sc.AddTransient<TechBoardPage>();
        Services = sc.BuildServiceProvider();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            _window = new MainWindow();
            _window.Activate();
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "App.OnLaunched");
            CrashLog.ShowFatal("Workshop OS failed to open", $"{ex.Message}\n\nDetails: {CrashLog.LogPath}");
        }
    }

    public static Window? MainWindowInstance => ((App)Current)._window;
}
