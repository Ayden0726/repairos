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
        InitializeComponent();
        Title = ClientBrand.AppName;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppTitleText.Text = ClientBrand.AppName;
        App.Services.GetRequiredService<IThemeService>().ApplySaved();
        App.Services.GetRequiredService<IUiPreferencesService>().ApplySaved();
        RootFrame.Navigate(typeof(ServerConnectPage));
    }
}
