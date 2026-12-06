using Microsoft.UI.Xaml;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.ViewModels;
using WorkshopOS.Client.Views;

namespace WorkshopOS.Client;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;
    private Window? _window;
    private bool _fatalUiFailure;

    public App()
    {
        AppStartup.ConfigureFromArgs(Environment.GetCommandLineArgs());
        AppStartup.SetStage(StartupStage.RuntimeInit);

        UnhandledException += OnUnhandledException;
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
            AppStartup.SetStage(StartupStage.Resources);
            InitializeComponent();
            WindowsNotify.EnsureIdentity();
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "App.InitializeComponent");
            CrashLog.ShowFatal("Workshop OS failed to start", $"{ex.Message}\n\nDetails: {CrashLog.LogPath}", ex);
            throw;
        }

        AppStartup.SetStage(StartupStage.DependencyInjection);
        var sc = new ServiceCollection();
        sc.AddSingleton<IAppSettingsStore, AppSettingsStore>();
        sc.AddSingleton<IThemeService, ThemeService>();
        sc.AddSingleton<IUiPreferencesService, UiPreferencesService>();
        sc.AddSingleton<IKeyboardShortcutsService, KeyboardShortcutsService>();
        sc.AddSingleton<INavigationService, NavigationService>();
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

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        CrashLog.Write(e.Exception, "Application.UnhandledException");
        var ex = e.Exception;
        var recoverable = ex is HttpRequestException
            or TaskCanceledException
            or OperationCanceledException
            or InvalidOperationException;

        // WinUI binding cast failures: mark handled so the process can stay on the current page,
        // but force a safe connect screen if we are still in early startup.
        if (ex is InvalidCastException || IsWinUiBindingFailure(ex))
        {
            e.Handled = true;
            if (AppStartup.Stage < StartupStage.Ready)
            {
                TryRecoverToConnect("A display error interrupted startup. You can reconnect or use Safe Mode.");
            }
            return;
        }

        if (recoverable && AppStartup.Stage >= StartupStage.ShowConnect && !_fatalUiFailure)
        {
            e.Handled = true;
            return;
        }

        // Fatal: keep process alive only long enough to show diagnostics; do not pretend we recovered.
        e.Handled = true;
        _fatalUiFailure = true;
        AppStartup.Fail(ex.Message);
        CrashLog.ShowFatal(
            "Workshop OS stopped",
            $"Workshop OS hit a serious error.\n\n{ex.Message}\n\nStage: {AppStartup.Stage}\nDetails: {CrashLog.LogPath}",
            ex);
    }

    private static bool IsWinUiBindingFailure(Exception ex)
    {
        var msg = ex.Message ?? "";
        return msg.Contains("IInspectable", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("TextBlock", StringComparison.OrdinalIgnoreCase);
    }

    private void TryRecoverToConnect(string status)
    {
        try
        {
            if (Services.GetService<INavigationService>() is { } nav)
            {
                nav.NavigateRoot(typeof(ServerConnectPage));
                if (Services.GetService<ServerConnectViewModel>() is { } vm)
                {
                    vm.StatusText = status;
                    vm.Error = null;
                    vm.Busy = false;
                }
            }
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "TryRecoverToConnect");
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            AppStartup.SetStage(StartupStage.LoadSettings);
            _ = Services.GetRequiredService<IAppSettingsStore>();

            AppStartup.SetStage(StartupStage.CreateMainWindow);
            var window = new MainWindow();
            _window = window;
            AppStartup.SetStage(StartupStage.RegisterMainWindow);

            window.Closed += (_, _) =>
            {
                try
                {
                    Services.GetService<TrayIconService>()?.Dispose();
                }
                catch (Exception ex)
                {
                    CrashLog.Write(ex, "MainWindow.Closed");
                }
            };

            AppStartup.SetStage(StartupStage.RootFrame);
            window.PrepareRootFrame();

            AppStartup.SetStage(StartupStage.ApplyAppearance);
            if (!AppStartup.SafeMode)
            {
                Services.GetRequiredService<IThemeService>().ApplySaved();
                Services.GetRequiredService<IUiPreferencesService>().ApplySaved();
            }

            AppStartup.SetStage(StartupStage.ShowConnect);
            window.ShowConnectScreen();

            window.Activate();
            AppStartup.SetStage(StartupStage.Ready);
        }
        catch (Exception ex)
        {
            AppStartup.Fail(ex.Message);
            CrashLog.Write(ex, "App.OnLaunched");
            CrashLog.ShowFatal("Workshop OS failed to open", $"{ex.Message}\n\nDetails: {CrashLog.LogPath}", ex);
        }
    }

    public static Window? MainWindowInstance => ((App)Current)._window;
}
