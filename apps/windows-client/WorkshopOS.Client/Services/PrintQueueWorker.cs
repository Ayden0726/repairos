namespace WorkshopOS.Client.Services;

public sealed class PrintQueueWorker
{
    private readonly ApiClient _api;
    private readonly NotificationCenter _notifications;
    private readonly IAppSettingsStore _settings;

    public PrintQueueWorker(ApiClient api, NotificationCenter notifications, IAppSettingsStore settings)
    {
        _api = api;
        _notifications = notifications;
        _settings = settings;
    }

    public async Task TickAsync()
    {
        try
        {
            var queue = await _api.GetPrintQueueAsync();
            foreach (var item in queue.Items.Where(i => i.Status is "queued" or "failed").Take(3))
            {
                try
                {
                    var printer = _settings.PrinterForKind(item.Kind);
                    await LabelPrint.PrintPdfAsync(
                        _api,
                        item.Path,
                        $"{item.Id}.pdf",
                        printer,
                        preferDialog: _settings.PreferPrintDialog && string.IsNullOrWhiteSpace(printer));
                    await _api.MarkPrintAsync(item.Id, "done");
                    _notifications.Raise("Print submitted", $"{item.Label}{(string.IsNullOrWhiteSpace(printer) ? "" : $" → {printer}")}", "print", item.JobId is null ? null : $"job:{item.JobId}", $"print-done:{item.Id}", toastOs: false);
                }
                catch (Exception ex)
                {
                    await _api.MarkPrintAsync(item.Id, "failed");
                    _notifications.Raise("Print retry needed", $"{item.Label}: {ex.Message}", "print", null, $"print-fail:{item.Id}:{DateTime.UtcNow:HHmm}", toastOs: true);
                }
            }
        }
        catch
        {
            /* offline */
        }
    }
}
