using System.Diagnostics;

namespace WorkshopOS.Client.Services;

/// <summary>
/// Sends PDFs to a Windows printer. ShellExecute print/printto is unreliable when Edge
/// (or another Store app) owns .pdf — those handlers often ignore printto. Prefer
/// SumatraPDF or Adobe when present; otherwise fall back to the shell verb / dialog.
/// </summary>
public static class LabelPrint
{
    /// <param name="openOnFailure">
    /// When true (manual Print center actions), open the PDF so staff can Ctrl+P.
    /// Background queue retries must pass false — otherwise every poll opens viewers.
    /// </param>
    public static async Task PrintPdfAsync(
        ApiClient api,
        string path,
        string fileName,
        string? printerName = null,
        bool preferDialog = false,
        bool openOnFailure = true)
    {
        var bytes = await api.DownloadBytesAsync(path);
        var dir = Path.Combine(Path.GetTempPath(), "WorkshopOS");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, fileName);
        await File.WriteAllBytesAsync(file, bytes);

        var errors = new List<string>();
        var printer = string.IsNullOrWhiteSpace(printerName) ? null : printerName.Trim();

        if (TryPrintWithSumatra(file, printer, preferDialog, out var sumatraError))
            return;
        if (sumatraError is not null) errors.Add(sumatraError);

        // Prefer-dialog skips Adobe silent print; keep adobeError assigned for CS0165.
        string? adobeError = null;
        if (!preferDialog && TryPrintWithAdobe(file, printer, out adobeError))
            return;
        if (adobeError is not null) errors.Add(adobeError);

        if (TryPrintWithShell(file, printer, preferDialog, out var shellError))
            return;
        if (shellError is not null) errors.Add(shellError);

        // Last resort only for intentional user-driven prints — never for auto queue ticks.
        if (openOnFailure)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = file,
                    UseShellExecute = true,
                });
            }
            catch
            {
                /* ignore open failure */
            }
        }

        var detail = errors.Count == 0 ? "No print handler accepted the job." : string.Join(" · ", errors);
        throw new InvalidOperationException(
            "Could not send the PDF to the printer. " +
            "Windows Edge/Store PDF apps often block silent print. " +
            "Install SumatraPDF (recommended) or Adobe Reader, set the exact printer name in Print center, " +
            "or tick Prefer Windows print dialogue. " +
            detail);
    }

    public static bool IsSumatraAvailable() => FindSumatra() is not null;

    public static string PrintHealthSummary()
    {
        var sumatra = IsSumatraAvailable();
        var adobe = FindAdobe() is not null;
        if (sumatra) return "SumatraPDF found — silent print ready.";
        if (adobe) return "Adobe Reader found. SumatraPDF is still recommended for labels.";
        return "No SumatraPDF or Adobe found. Background prints may open PDF windows — install SumatraPDF.";
    }

    private static bool TryPrintWithSumatra(string file, string? printer, bool preferDialog, out string? error)
    {
        error = null;
        var exe = FindSumatra();
        if (exe is null)
        {
            error = "SumatraPDF not found";
            return false;
        }

        try
        {
            string args;
            if (preferDialog)
                args = $"-print-dialog -exit-when-done \"{file}\"";
            else if (printer is null)
                args = $"-print-to-default -silent \"{file}\"";
            else
                args = $"-print-to \"{printer}\" -silent \"{file}\"";

            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (process is null)
            {
                error = "SumatraPDF did not start";
                return false;
            }

            if (!process.WaitForExit(90_000))
            {
                try { process.Kill(entireProcessTree: true); } catch { /* ignore */ }
                error = "SumatraPDF print timed out";
                return false;
            }

            if (process.ExitCode != 0)
            {
                error = $"SumatraPDF exit {process.ExitCode}";
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            error = $"SumatraPDF: {ex.Message}";
            return false;
        }
    }

    private static bool TryPrintWithAdobe(string file, string? printer, out string? error)
    {
        error = null;
        var exe = FindAdobe();
        if (exe is null)
        {
            error = "Adobe Reader/Acrobat not found";
            return false;
        }

        try
        {
            // Acrobat silent print: /t <file> <printer>
            var args = printer is null
                ? $"/t \"{file}\""
                : $"/t \"{file}\" \"{printer}\"";

            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (process is null)
            {
                error = "Adobe did not start";
                return false;
            }

            // Adobe often stays open; treat a successful start as submitted.
            process.WaitForExit(5_000);
            return true;
        }
        catch (Exception ex)
        {
            error = $"Adobe: {ex.Message}";
            return false;
        }
    }

    private static bool TryPrintWithShell(string file, string? printer, bool preferDialog, out string? error)
    {
        error = null;
        try
        {
            var info = new ProcessStartInfo
            {
                FileName = file,
                UseShellExecute = true,
            };

            if (preferDialog || printer is null)
            {
                info.Verb = "print";
                if (!VerbAvailable(info, "print"))
                {
                    error = "Shell 'print' verb not registered for PDF (Edge often owns .pdf without it)";
                    return false;
                }
            }
            else
            {
                info.Verb = "printto";
                info.Arguments = $"\"{printer}\"";
                if (!VerbAvailable(info, "printto"))
                {
                    error = "Shell 'printto' verb not registered for PDF";
                    return false;
                }
            }

            var started = Process.Start(info);
            if (started is null)
            {
                error = "Windows rejected the shell print request";
                return false;
            }

            // Give the handler a moment; do not kill — that cancels many print jobs.
            try { started.WaitForInputIdle(3_000); } catch { /* console/store apps */ }
            return true;
        }
        catch (Exception ex)
        {
            error = $"Shell print: {ex.Message}";
            return false;
        }
    }

    private static bool VerbAvailable(ProcessStartInfo info, string verb)
    {
        try
        {
            var verbs = info.Verbs;
            return verbs.Any(v => string.Equals(v, verb, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            // Verbs enumeration is imperfect on Win10+; attempt anyway.
            return true;
        }
    }

    private static string? FindSumatra()
    {
        var names = new[] { "SumatraPDF.exe", "SumatraPDF-32.exe" };
        foreach (var name in names)
        {
            var beside = Path.Combine(AppContext.BaseDirectory, name);
            if (File.Exists(beside)) return beside;
        }

        var candidates = new List<string>();
        foreach (var root in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                 })
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            candidates.Add(Path.Combine(root, "SumatraPDF", "SumatraPDF.exe"));
            candidates.Add(Path.Combine(root, "SumatraPDF", "SumatraPDF-32.exe"));
        }

        foreach (var path in candidates)
        {
            if (File.Exists(path)) return path;
        }

        return FindOnPath("SumatraPDF.exe");
    }

    private static string? FindAdobe()
    {
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        };

        foreach (var root in roots)
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            var adobe = Path.Combine(root, "Adobe");
            if (!Directory.Exists(adobe)) continue;

            foreach (var exe in Directory.EnumerateFiles(adobe, "Acrobat.exe", SearchOption.AllDirectories)
                         .Concat(Directory.EnumerateFiles(adobe, "AcroRd32.exe", SearchOption.AllDirectories))
                         .Take(8))
            {
                return exe;
            }
        }

        return FindOnPath("Acrobat.exe") ?? FindOnPath("AcroRd32.exe");
    }

    private static string? FindOnPath(string fileName)
    {
        var path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(path)) return null;
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                var full = Path.Combine(dir, fileName);
                if (File.Exists(full)) return full;
            }
            catch
            {
                /* bad path entry */
            }
        }

        return null;
    }
}
