using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Windows.UI.Text;
using WorkshopOS.Client.Models;

namespace WorkshopOS.Client.Services;

public sealed partial class AppNotificationItem : ObservableObject
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    /// <summary>When set, persisted read state is synced with <c>/api/notifications*</c>.</summary>
    public string? ServerId { get; init; }
    public string Title { get; init; } = "";
    public string Body { get; init; } = "";
    public string? Href { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.Now;
    public string Kind { get; init; } = "info";

    [ObservableProperty] private bool isRead;

    partial void OnIsReadChanged(bool value)
    {
        OnPropertyChanged(nameof(ListOpacity));
        OnPropertyChanged(nameof(TitleWeight));
    }

    public double ListOpacity => IsRead ? 0.62 : 1.0;

    public FontWeight TitleWeight => IsRead ? FontWeights.Normal : FontWeights.SemiBold;
}

public sealed class NotificationCenter
{
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly DispatcherQueue? _queue = DispatcherQueue.GetForCurrentThread();
    private readonly IAppSettingsStore _settings;
    private string? _lastSince;
    private string? _viewerRole;

    public NotificationCenter(IAppSettingsStore settings) => _settings = settings;

    public ObservableCollection<AppNotificationItem> Items { get; } = new();
    public event Action<AppNotificationItem>? Raised;
    public event Action? Changed;

    public int UnreadCount => Items.Count(i => !i.IsRead);

    public void SetViewerRole(string? role) => _viewerRole = role;

    public void Raise(string title, string body, string kind = "info", string? href = null, string? dedupeKey = null, bool toastOs = true)
    {
        if (!ShouldShow(kind)) return;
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
            Trim();
            Changed?.Invoke();
            Raised?.Invoke(item);
            if (toastOs && !IsMuted(kind)) WindowsNotify.TryShow(title, body);
        }
        RunOnUi(add);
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

    public void IngestServer(IEnumerable<NotificationDto>? notes)
    {
        if (notes is null) return;
        foreach (var note in notes)
        {
            if (!ShouldShow(note.Kind)) continue;
            var key = $"server:{note.Id}";
            var existing = Items.FirstOrDefault(i => string.Equals(i.ServerId, note.Id, StringComparison.Ordinal));
            if (existing is not null)
            {
                existing.IsRead = note.Read;
                continue;
            }
            if (!_seen.Add(key)) continue;
            var at = TryParseAt(note.CreatedAt);
            var item = new AppNotificationItem
            {
                Id = note.Id,
                ServerId = note.Id,
                Title = note.Title,
                Body = note.Body,
                Kind = note.Kind,
                Href = note.Href,
                At = at,
                IsRead = note.Read,
            };
            void add()
            {
                Items.Insert(0, item);
                Trim();
                Changed?.Invoke();
                if (!note.Read && !IsMuted(note.Kind))
                {
                    Raised?.Invoke(item);
                    WindowsNotify.TryShow(note.Title, note.Body);
                }
            }
            RunOnUi(add);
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
        foreach (var job in inbox.Ready ?? Enumerable.Empty<InboxReadyDto>())
            Raise($"Ready · {job.Number}", $"{job.CustomerName} · {job.Device}", "ready", $"job:{job.Id}", $"inbox-ready:{job.Id}", toastOs: true);
        foreach (var part in inbox.LowStock ?? Enumerable.Empty<InboxStockDto>())
            Raise($"Low stock · {part.Sku}", $"{part.Name} · {part.Available} left", "stock", $"part:{part.Id}", $"inbox-stock:{part.Id}", toastOs: true);
        foreach (var walk in inbox.WalkIns ?? Enumerable.Empty<WalkInDto>())
            Raise("Walk-in waiting", $"{walk.Name}{(string.IsNullOrWhiteSpace(walk.Device) ? "" : $" · {walk.Device}")}", "walk_in", $"walkin:{walk.Id}", $"inbox-walk:{walk.Id}", toastOs: true);
    }

    private void RunOnUi(Action action)
    {
        if (_queue is null || _queue.HasThreadAccess) action();
        else _queue.TryEnqueue(() => action());
    }

    public string? Since => _lastSince;

    private bool ShouldShow(string? kind)
    {
        if (IsMuted(kind)) return false;
        return NotificationAccess.CanShowKind(_viewerRole, kind);
    }

    private bool IsMuted(string? kind)
    {
        var k = (kind ?? "").Trim().ToLowerInvariant();
        return !string.IsNullOrWhiteSpace(k) && _settings.IsNotificationKindMuted(k);
    }

    private void Trim()
    {
        while (Items.Count > 80) Items.RemoveAt(Items.Count - 1);
    }

    private static DateTimeOffset TryParseAt(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return DateTimeOffset.Now;
        if (DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dto))
            return dto;
        return DateTimeOffset.Now;
    }
}