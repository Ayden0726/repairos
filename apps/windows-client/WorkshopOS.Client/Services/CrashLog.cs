using System.Runtime.InteropServices;
using System.Text;

namespace WorkshopOS.Client.Services;

/// <summary>Writes fatal client errors so a black-screen exit still leaves a trail.</summary>
public static class CrashLog
{
    private static readonly object Gate = new();

    public static string LogPath =>
        Path.Combine(AppSettingsStore.SettingsDirectory, "crash.log");

    public static void Write(Exception? ex, string? context = null)
    {
        try
        {
            Directory.CreateDirectory(AppSettingsStore.SettingsDirectory);
            var sb = new StringBuilder();
            sb.AppendLine($"==== {DateTime.Now:yyyy-MM-dd HH:mm:ss} ====");
            sb.AppendLine($"Version: {ClientBrand.VersionLabel}");
            if (!string.IsNullOrWhiteSpace(context))
                sb.AppendLine($"Context: {context}");
            if (ex is null)
                sb.AppendLine("(no exception object)");
            else
            {
                sb.AppendLine(ex.GetType().FullName);
                sb.AppendLine(ex.Message);
                sb.AppendLine(ex.StackTrace);
                if (ex.InnerException is not null)
                {
                    sb.AppendLine("--- inner ---");
                    sb.AppendLine(ex.InnerException.GetType().FullName);
                    sb.AppendLine(ex.InnerException.Message);
                    sb.AppendLine(ex.InnerException.StackTrace);
                }
            }
            sb.AppendLine();
            lock (Gate)
            {
                File.AppendAllText(LogPath, sb.ToString());
            }
        }
        catch
        {
            /* never throw from the crash logger */
        }
    }

    public static void ShowFatal(string title, string body)
    {
        try
        {
            MessageBoxW(IntPtr.Zero, body, title, 0x00000010u /* MB_ICONERROR */);
        }
        catch
        {
            /* best effort */
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);
}
