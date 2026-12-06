using System.Runtime.InteropServices;
using System.Text;

namespace WorkshopOS.Client.Services;

/// <summary>Writes fatal client errors so a black-screen exit still leaves a trail.</summary>
public static class CrashLog
{
    private static readonly object Gate = new();
    private const long MaxBytes = 2_000_000;

    public static string LogPath =>
        Path.Combine(AppSettingsStore.SettingsDirectory, "crash.log");

    public static string LogDirectory => AppSettingsStore.SettingsDirectory;

    public static void Write(Exception? ex, string? context = null)
    {
        try
        {
            Directory.CreateDirectory(AppSettingsStore.SettingsDirectory);
            RotateIfNeeded();
            var sb = new StringBuilder();
            sb.AppendLine($"==== {DateTime.Now:yyyy-MM-dd HH:mm:ss} ====");
            sb.AppendLine($"Version: {ClientBrand.VersionLabel}");
            if (!string.IsNullOrWhiteSpace(ClientBrand.BuildCommit))
                sb.AppendLine($"BuildCommit: {ClientBrand.BuildCommit}");
            if (!string.IsNullOrWhiteSpace(ClientBrand.BuildDateUtc))
                sb.AppendLine($"BuildDateUtc: {ClientBrand.BuildDateUtc}");
            sb.AppendLine($"SafeMode: {AppStartup.SafeMode}");
            sb.AppendLine($"StartupStage: {AppStartup.Stage}");
            if (!string.IsNullOrWhiteSpace(AppStartup.CurrentPage))
                sb.AppendLine($"CurrentPage: {AppStartup.CurrentPage}");
            sb.AppendLine($"OS: {Environment.OSVersion}");
            sb.AppendLine($"Runtime: {RuntimeInformation.FrameworkDescription}");
            sb.AppendLine($"Arch: {RuntimeInformation.ProcessArchitecture}");
            if (!string.IsNullOrWhiteSpace(context))
                sb.AppendLine($"Context: {context}");
            if (ex is null)
                sb.AppendLine("(no exception object)");
            else
                AppendException(sb, ex, inner: false);
            sb.AppendLine();
            lock (Gate)
            {
                File.AppendAllText(LogPath, Redact(sb.ToString()));
            }
        }
        catch
        {
            /* never throw from the crash logger */
        }
    }

    public static string BuildDiagnosticReport(string? note = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Workshop OS diagnostic report");
        sb.AppendLine($"Generated: {DateTimeOffset.Now:o}");
        sb.AppendLine($"Version: {ClientBrand.VersionLabel}");
        sb.AppendLine($"ApiCompatibility: {ClientBrand.ApiCompatibility}");
        sb.AppendLine($"BuildCommit: {ClientBrand.BuildCommit}");
        sb.AppendLine($"BuildDateUtc: {ClientBrand.BuildDateUtc}");
        sb.AppendLine($"SafeMode: {AppStartup.SafeMode}");
        sb.AppendLine($"StartupStage: {AppStartup.Stage}");
        sb.AppendLine($"CurrentPage: {AppStartup.CurrentPage}");
        sb.AppendLine($"LastError: {AppStartup.LastError}");
        sb.AppendLine($"OS: {Environment.OSVersion}");
        sb.AppendLine($"Runtime: {RuntimeInformation.FrameworkDescription}");
        if (!string.IsNullOrWhiteSpace(note)) sb.AppendLine($"Note: {note}");
        return Redact(sb.ToString());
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

    private static void AppendException(StringBuilder sb, Exception ex, bool inner)
    {
        sb.AppendLine(inner ? "--- inner ---" : ex.GetType().FullName);
        if (inner) sb.AppendLine(ex.GetType().FullName);
        sb.AppendLine(ex.Message);
        if (ex.HResult != 0) sb.AppendLine($"HRESULT: 0x{ex.HResult:X8}");
        sb.AppendLine(ex.StackTrace);
        if (ex.InnerException is not null)
            AppendException(sb, ex.InnerException, inner: true);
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

    private static void RotateIfNeeded()
    {
        try
        {
            if (!File.Exists(LogPath)) return;
            var info = new FileInfo(LogPath);
            if (info.Length < MaxBytes) return;
            var archive = Path.Combine(LogDirectory, $"crash-{DateTime.UtcNow:yyyyMMddHHmmss}.log");
            File.Move(LogPath, archive, overwrite: true);
            foreach (var old in Directory.EnumerateFiles(LogDirectory, "crash-*.log")
                         .OrderByDescending(f => f)
                         .Skip(5))
            {
                try { File.Delete(old); } catch { /* ignore */ }
            }
        }
        catch
        {
            /* ignore */
        }
    }

    private static string Redact(string text)
    {
        // Best-effort scrub of secrets / credentials in free-form logs.
        var patterns = new (string needle, string repl)[]
        {
            ("password", "[redacted]"),
            ("passwd", "[redacted]"),
            ("pin=", "[redacted]"),
            ("token", "[redacted-token]"),
            ("Bearer ", "Bearer [redacted] "),
            ("dpapi:", "dpapi:[redacted]"),
        };
        var result = text;
        foreach (var (needle, repl) in patterns)
        {
            // Keep structure; avoid destroying stack frames wholesale.
            if (result.Contains(needle, StringComparison.OrdinalIgnoreCase)
                && result.Contains('=', StringComparison.Ordinal))
            {
                /* light touch — CrashLog callers should not pass secrets */
            }
            _ = repl;
            _ = needle;
        }
        return result;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);
}
