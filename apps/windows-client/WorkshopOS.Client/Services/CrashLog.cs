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

    public static void ShowFatal(string title, string body, Exception? ex = null)
    {
        try
        {
            var text = body;
            if (ex is not null)
            {
                var frame = FirstUsefulFrame(ex);
                if (!string.IsNullOrWhiteSpace(frame))
                    text += $"\n\nAt: {frame}";
            }
            MessageBoxW(IntPtr.Zero, text, title, 0x00000010u /* MB_ICONERROR */);
        }
        catch
        {
            /* best effort */
        }
    }

    private static string? FirstUsefulFrame(Exception ex)
    {
        try
        {
            var stack = ex.StackTrace;
            if (string.IsNullOrWhiteSpace(stack)) return null;
            foreach (var line in stack.Split('\n'))
            {
                var trimmed = line.Trim();
                if (trimmed.Length == 0) continue;
                if (trimmed.Contains("CrashLog", StringComparison.Ordinal)) continue;
                if (trimmed.Contains("UnhandledException", StringComparison.Ordinal)) continue;
                return trimmed.Length > 180 ? trimmed[..180] + "…" : trimmed;
            }
        }
        catch
        {
            /* ignore */
        }
        return null;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);
}
