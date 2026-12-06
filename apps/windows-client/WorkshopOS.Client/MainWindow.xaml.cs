using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.Views;

namespace WorkshopOS.Client;

public sealed partial class MainWindow : Window
{
    public Frame AppRootFrame => RootFrame;

    public MainWindow()
    {
        try
        {
            InitializeComponent();
            Title = ClientBrand.AppName;
            ExtendsContentIntoTitleBar = true;
            SetTitleBar(AppTitleBar);
            AppTitleText.Text = ClientBrand.AppName;
            App.Services.GetRequiredService<IThemeService>().ApplySaved();
            App.Services.GetRequiredService<IUiPreferencesService>().ApplySaved();
            if (!RootFrame.Navigate(typeof(ServerConnectPage)))
                throw new InvalidOperationException("Could not open the connect screen.");
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "MainWindow.ctor");
            try
            {
                // Last-resort visible UI if ServerConnectPage XAML fails to load.
                var fallback = new TextBlock
                {
                    Text = $"Workshop OS could not open.\n\n{ex.Message}\n\nSee {CrashLog.LogPath}",
                    Margin = new Thickness(24),
                    TextWrapping = TextWrapping.Wrap,
                };
                Content = fallback;
            }
            catch
            {
                CrashLog.ShowFatal("Workshop OS failed to open", $"{ex.Message}\n\nDetails: {CrashLog.LogPath}");
            }
        }
    }
}
