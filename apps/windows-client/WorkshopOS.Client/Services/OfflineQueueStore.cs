using System.Text.Json;
using System.Text.RegularExpressions;

namespace WorkshopOS.Client.Services;

public sealed record OfflineQueuedMutation(
    Guid ClientMutationId,
    string Method,
    string Path,
    string? BodyJson,
    DateTimeOffset QueuedAt);

public sealed class OfflineQueueStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly Regex[] Queueable =
    [
        new(@"^/api/jobs/[^/]+/notes$", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"^/api/jobs/[^/]+/tray$", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"^/api/jobs/[^/]+/checks$", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"^/api/jobs/[^/]+/timers$", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"^/api/timers/[^/]+/(pause|resume|stop)$", RegexOptions.IgnoreCase | RegexOptions.Compiled),
    ];

    private readonly string _path;

    public OfflineQueueStore()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ClientBrand.SettingsFolderName);
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "offline-queue.json");
    }

    public int Count => Load().Count;
    public IReadOnlyList<OfflineQueuedMutation> Peek() => Load();

    public static bool CanQueue(string method, string path)
    {
        if (!string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(method, "PUT", StringComparison.OrdinalIgnoreCase))
            return false;
        return Queueable.Any(r => r.IsMatch(path));
    }

    public void Enqueue(string method, string path, string? bodyJson)
    {
        var list = Load();
        list.Add(new OfflineQueuedMutation(Guid.NewGuid(), method, path, bodyJson, DateTimeOffset.UtcNow));
        Save(list);
    }

    public void Remove(Guid id)
    {
        var list = Load();
        list.RemoveAll(x => x.ClientMutationId == id);
        Save(list);
    }

    public void Clear() => Save(new List<OfflineQueuedMutation>());

    private List<OfflineQueuedMutation> Load()
    {
        try
        {
            if (!File.Exists(_path)) return new();
            return JsonSerializer.Deserialize<List<OfflineQueuedMutation>>(File.ReadAllText(_path), JsonOptions) ?? new();
        }
        catch { return new(); }
    }

    private void Save(List<OfflineQueuedMutation> list) =>
        File.WriteAllText(_path, JsonSerializer.Serialize(list, JsonOptions));
}
