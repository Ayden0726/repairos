using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace WorkshopOS.Client.Services;

public static class WindowsNotify
{
    private const string Aumid = "TechBenchNQ.WorkshopOS";
    private static bool _aumidSet;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    public static void EnsureIdentity()
    {
        if (_aumidSet) return;
        try { SetCurrentProcessExplicitAppUserModelID(Aumid); } catch { /* best effort */ }
        _aumidSet = true;
    }

    /// <summary>Windows toast when the app is not full screen (in-app toasts always still fire).</summary>
    public static void TryShow(string title, string body)
    {
        try
        {
            EnsureIdentity();
            if (IsAppFullScreen()) return;

            var xml = $"""
                <toast>
                  <visual>
                    <binding template="ToastGeneric">
                      <text>{Escape(title)}</text>
                      <text>{Escape(body)}</text>
                    </binding>
                  </visual>
                </toast>
                """;
            var doc = new XmlDocument();
            doc.LoadXml(xml);
            ToastNotificationManager.CreateToastNotifier(Aumid).Show(new ToastNotification(doc));
        }
        catch
        {
            /* unpackaged toast may fail without shortcut registration; in-app toast still works */
        }
    }

    public static bool IsAppFullScreen()
    {
        try
        {
            if (App.MainWindowInstance is not MainWindow window) return false;
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
            var id = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
            var appWindow = AppWindow.GetFromWindowId(id);
            return appWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen;
        }
        catch
        {
            return false;
        }
    }

    private static string Escape(string value) =>
        System.Security.SecurityElement.Escape(value) ?? value;
}
