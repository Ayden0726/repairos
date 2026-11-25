using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.Services;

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

        // ALWAYS open ServerConnect (pairing / URL) first.
        // Never start on Bootstrap / "Connecting to server…" — that splash hung users
        // whenever a stale ServerUrl existed. Connect UI works offline; user connects when ready.
        RootFrame.Navigate(typeof(Views.ServerConnectPage));
    }
}
