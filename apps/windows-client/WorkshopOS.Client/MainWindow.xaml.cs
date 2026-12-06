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
            Title = ClientBrand.AppName + (AppStartup.SafeMode ? " (Safe Mode)" : "");
            ExtendsContentIntoTitleBar = true;
            SetTitleBar(AppTitleBar);
            AppTitleText.Text = AppStartup.SafeMode
                ? $"{ClientBrand.AppName} · Safe Mode"
                : ClientBrand.AppName;
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "MainWindow.ctor");
            try
            {
                Content = new TextBlock
                {
                    Text = $"Workshop OS could not open.\n\n{ex.Message}\n\nSee {CrashLog.LogPath}",
                    Margin = new Thickness(24),
                    TextWrapping = TextWrapping.Wrap,
                };
            }
            catch
            {
                CrashLog.ShowFatal("Workshop OS failed to open", $"{ex.Message}\n\nDetails: {CrashLog.LogPath}", ex);
            }
        }
    }

    /// <summary>Called after App assigns MainWindowInstance so theme/nav can resolve the window.</summary>
    public void PrepareRootFrame()
    {
        // Frame already exists from XAML; nothing else required yet.
    }

    public void ShowConnectScreen()
    {
        try
        {
            if (!RootFrame.Navigate(typeof(ServerConnectPage)))
                throw new InvalidOperationException("Could not open the connect screen.");
            AppStartup.CurrentPage = nameof(ServerConnectPage);
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "MainWindow.ShowConnectScreen");
            Content = new TextBlock
            {
                Text = $"Workshop OS could not open the connect screen.\n\n{ex.Message}\n\nSee {CrashLog.LogPath}\n\nTry launching with --safe-mode",
                Margin = new Thickness(24),
                TextWrapping = TextWrapping.Wrap,
            };
        }
    }
}
