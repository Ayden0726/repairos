using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using WorkshopOS.Client.Models;

namespace WorkshopOS.Client.Services;

public sealed partial class AppNotificationItem : ObservableObject
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Title { get; init; } = "";
    public string Body { get; init; } = "";
    public string? Href { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.Now;
    public string Kind { get; init; } = "info";

    [ObservableProperty] private bool isRead;
}

public sealed class NotificationCenter
{
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly DispatcherQueue _queue = DispatcherQueue.GetForCurrentThread();
    private string? _lastSince;

    public ObservableCollection<AppNotificationItem> Items { get; } = new();
    public event Action<AppNotificationItem>? Raised;
    public event Action? Changed;

    public int UnreadCount => Items.Count(i => !i.IsRead);

    public void Raise(string title, string body, string kind = "info", string? href = null, string? dedupeKey = null, bool toastOs = true)
    {
        if (!string.IsNullOrWhiteSpace(dedupeKey) && !_seen.Add(dedupeKey)) return;
        var item = new AppNotificationItem
        {
            Title = title,
            Body = body,
            Kind = kind,
            Href = href,
            At = DateTimeOffset.Now,
        };
        void add()
        {
            Items.Insert(0, item);
            while (Items.Count > 80) Items.RemoveAt(Items.Count - 1);
            Changed?.Invoke();
            Raised?.Invoke(item);
            if (toastOs) WindowsNotify.TryShow(title, body);
        }
        if (_queue.HasThreadAccess) add();
        else _queue.TryEnqueue(add);
    }

    public void MarkAllRead()
    {
        foreach (var item in Items) item.IsRead = true;
        Changed?.Invoke();
    }

    public void MarkRead(AppNotificationItem item)
    {
        item.IsRead = true;
        Changed?.Invoke();
    }

    public void IngestServer(IEnumerable<NotificationDto> notes)
    {
        foreach (var note in notes.Reverse())
        {
            Raise(note.Title, note.Body, note.Kind, note.Href, note.Id, toastOs: true);
            if (string.CompareOrdinal(note.CreatedAt, _lastSince ?? "") > 0)
                _lastSince = note.CreatedAt;
        }
    }

    public void IngestInbox(InboxSnapshotDto inbox, bool serverOnline)
    {
        if (!serverOnline)
        {
            Raise("Server offline", "Showing cached data. Queued changes will sync when the server answers.", "offline", null, "local:offline", toastOs: true);
            return;
        }
        foreach (var job in inbox.Ready)
            Raise($"Ready · {job.Number}", $"{job.CustomerName} · {job.Device}", "ready", $"job:{job.Id}", $"inbox-ready:{job.Id}", toastOs: true);
        foreach (var part in inbox.LowStock)
            Raise($"Low stock · {part.Sku}", $"{part.Name} · {part.Available} left", "stock", $"part:{part.Id}", $"inbox-stock:{part.Id}", toastOs: true);
        foreach (var walk in inbox.WalkIns)
            Raise("Walk-in waiting", $"{walk.Name}{(string.IsNullOrWhiteSpace(walk.Device) ? "" : $" · {walk.Device}")}", "walk_in", $"walkin:{walk.Id}", $"inbox-walk:{walk.Id}", toastOs: true);
    }

    public string? Since => _lastSince;
}
