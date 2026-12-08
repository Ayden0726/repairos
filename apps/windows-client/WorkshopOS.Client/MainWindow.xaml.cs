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
            // Drop any previous failed page so a retry does not reuse a broken visual tree.
            RootFrame.Content = null;
            if (!RootFrame.Navigate(typeof(ServerConnectPage)))
                throw new InvalidOperationException("Could not open the connect screen.");
            AppStartup.CurrentPage = nameof(ServerConnectPage);
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "MainWindow.ShowConnectScreen");
            Content = BuildConnectFailureUi(ex);
        }
    }

    private UIElement BuildConnectFailureUi(Exception ex)
    {
        var panel = new StackPanel
        {
            Spacing = 12,
            Margin = new Thickness(24),
            MaxWidth = 520,
        };
        panel.Children.Add(new TextBlock
        {
            Text = "Workshop OS could not open the connect screen.",
            FontSize = 20,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(new TextBlock
        {
            Text = ex.Message,
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"See {CrashLog.LogPath}",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.8,
        });
        var retry = new Button { Content = "Retry connect screen", HorizontalAlignment = HorizontalAlignment.Left };
        retry.Click += (_, _) =>
        {
            try
            {
                Content = RootFrame;
                ShowConnectScreen();
            }
            catch (Exception retryEx)
            {
                CrashLog.Write(retryEx, "MainWindow.ShowConnectScreen.Retry");
            }
        };
        panel.Children.Add(retry);
        panel.Children.Add(new TextBlock
        {
            Text = "If this keeps failing: rebuild with a clean client (delete packaging\\out\\client), or launch with --safe-mode.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.8,
        });
        return panel;
    }
}
