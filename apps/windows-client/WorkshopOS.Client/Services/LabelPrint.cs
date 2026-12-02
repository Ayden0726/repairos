using System.Diagnostics;

namespace WorkshopOS.Client.Services;

public static class LabelPrint
{
    public static async Task PrintPdfAsync(ApiClient api, string path, string fileName, string? printerName = null, bool preferDialog = false)
    {
        var bytes = await api.DownloadBytesAsync(path);
        var dir = Path.Combine(Path.GetTempPath(), "WorkshopOS");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, fileName);
        await File.WriteAllBytesAsync(file, bytes);

        // Direct local Windows print: shell print / printto against installed drivers.
        // Reports "submitted" when Windows accepts the process start — not physical page confirmation.
        if (preferDialog || string.IsNullOrWhiteSpace(printerName))
        {
            var started = Process.Start(new ProcessStartInfo
            {
                FileName = file,
                UseShellExecute = true,
                Verb = "print",
            });
            if (started is null)
                throw new InvalidOperationException("Windows did not accept the print job.");
            return;
        }

        var printTo = Process.Start(new ProcessStartInfo
        {
            FileName = file,
            UseShellExecute = true,
            Verb = "printto",
            Arguments = $"\"{printerName.Trim()}\"",
        });
        if (printTo is null)
            throw new InvalidOperationException($"Windows did not accept the print job for printer '{printerName}'.");
    }
}
