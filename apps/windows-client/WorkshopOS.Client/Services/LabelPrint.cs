using System.Diagnostics;

namespace WorkshopOS.Client.Services;

public static class LabelPrint
{
    public static async Task PrintPdfAsync(ApiClient api, string path, string fileName)
    {
        var bytes = await api.DownloadBytesAsync(path);
        var dir = Path.Combine(Path.GetTempPath(), "WorkshopOS");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, fileName);
        await File.WriteAllBytesAsync(file, bytes);
        Process.Start(new ProcessStartInfo
        {
            FileName = file,
            UseShellExecute = true,
            Verb = "print",
        });
    }
}
