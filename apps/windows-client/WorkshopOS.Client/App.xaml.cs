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
        InitializeComponent();
        var sc = new ServiceCollection();
        sc.AddSingleton<IAppSettingsStore, AppSettingsStore>();
        sc.AddSingleton<OfflineQueueStore>();
        sc.AddSingleton<AuthSession>();
        sc.AddSingleton<ApiClient>();
        sc.AddTransient<ServerConnectViewModel>();
        sc.AddTransient<SetupViewModel>();
        sc.AddTransient<LoginViewModel>();
        sc.AddTransient<ShellViewModel>();
        sc.AddTransient<JobsViewModel>();
        sc.AddTransient<JobDetailViewModel>();
        sc.AddTransient<NewJobViewModel>();
        sc.AddTransient<CustomersViewModel>();
        sc.AddTransient<InventoryViewModel>();
        sc.AddTransient<PosViewModel>();
        sc.AddTransient<SettingsViewModel>();
        sc.AddTransient<ServerConnectPage>();
        sc.AddTransient<SetupPage>();
        sc.AddTransient<LoginPage>();
        sc.AddTransient<ShellPage>();
        sc.AddTransient<JobsPage>();
        sc.AddTransient<JobDetailPage>();
        sc.AddTransient<NewJobPage>();
        sc.AddTransient<CustomersPage>();
        sc.AddTransient<InventoryPage>();
        sc.AddTransient<PosPage>();
        sc.AddTransient<SettingsPage>();
        Services = sc.BuildServiceProvider();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new MainWindow();
        _window.Activate();
    }

    public static Window? MainWindowInstance => ((App)Current)._window;
}
