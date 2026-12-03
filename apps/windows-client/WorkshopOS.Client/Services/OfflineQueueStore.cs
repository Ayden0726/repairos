using System.Text.Json;
using System.Text.RegularExpressions;

namespace WorkshopOS.Client.Services;

public sealed record OfflineQueuedMutation(
    Guid ClientMutationId,
    string Method,
    string Path,
    string? BodyJson,
    DateTimeOffset QueuedAt,
    string? EmployeeId = null);

/// <summary>
/// Queues only safe, non-financial workshop mutations while offline.
/// Payments, refunds, inventory deductions, role changes, and admin actions are never queued.
/// Queue entries are scoped to the employee who created them and cleared on logout / switch.
/// </summary>
public sealed class OfflineQueueStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>Whitelist of paths that may be queued offline (draft-safe workshop actions only).</summary>
    private static readonly Regex[] Queueable =
    [
        new(@"^/api/jobs/[^/]+/notes$", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"^/api/jobs/[^/]+/tray$", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"^/api/jobs/[^/]+/checks$", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"^/api/jobs/[^/]+/timers$", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"^/api/timers/[^/]+/(pause|resume|stop)$", RegexOptions.IgnoreCase | RegexOptions.Compiled),
    ];

    /// <summary>Hard denylist — never queue even if someone widens the whitelist by mistake.</summary>
    private static readonly Regex[] NeverQueue =
    [
        new(@"payment|refund|pos|checkout|square|credit|discount|invoice|cash-register|stock|inventory|receive|adjust|purchase|role|permission|user|employee|setup|backup|restore|export|mfa|password|pin", RegexOptions.IgnoreCase | RegexOptions.Compiled),
    ];

    private readonly string _path;
    private string? _activeEmployeeId;

    public OfflineQueueStore()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ClientBrand.SettingsFolderName);
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "offline-queue.json");
    }

    public void SetActiveEmployee(string? employeeId) => _activeEmployeeId = string.IsNullOrWhiteSpace(employeeId) ? null : employeeId.Trim();

    public int Count => PeekForActive().Count;
    public IReadOnlyList<OfflineQueuedMutation> Peek() => PeekForActive();

    public static bool CanQueue(string method, string path)
    {
        if (!string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(method, "PUT", StringComparison.OrdinalIgnoreCase))
            return false;
        if (NeverQueue.Any(r => r.IsMatch(path)))
            return false;
        return Queueable.Any(r => r.IsMatch(path));
    }

    public void Enqueue(string method, string path, string? bodyJson)
    {
        if (!CanQueue(method, path))
            throw new InvalidOperationException("This action cannot be queued offline. Reconnect and try again.");
        if (string.IsNullOrWhiteSpace(_activeEmployeeId))
            throw new InvalidOperationException("Sign in before queueing offline changes.");

        var list = Load();
        list.Add(new OfflineQueuedMutation(
            Guid.NewGuid(),
            method,
            path,
            bodyJson,
            DateTimeOffset.UtcNow,
            _activeEmployeeId));
        Save(list);
    }

    public void Remove(Guid id)
    {
        var list = Load();
        list.RemoveAll(x => x.ClientMutationId == id);
        Save(list);
    }

    /// <summary>Drop every queued mutation (e.g. after logout or account switch).</summary>
    public void Clear() => Save(new List<OfflineQueuedMutation>());

    /// <summary>Drop only the current employee's queue; leave other workstation drafts untouched when switching.</summary>
    public void ClearForActiveEmployee()
    {
        if (string.IsNullOrWhiteSpace(_activeEmployeeId))
        {
            Clear();
            return;
        }
        var list = Load();
        list.RemoveAll(x =>
            string.IsNullOrWhiteSpace(x.EmployeeId) ||
            string.Equals(x.EmployeeId, _activeEmployeeId, StringComparison.Ordinal));
        Save(list);
    }

    private List<OfflineQueuedMutation> PeekForActive()
    {
        var list = Load();
        if (string.IsNullOrWhiteSpace(_activeEmployeeId))
            return list.Where(x => string.IsNullOrWhiteSpace(x.EmployeeId)).ToList();
        return list
            .Where(x => string.Equals(x.EmployeeId, _activeEmployeeId, StringComparison.Ordinal))
            .ToList();
    }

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
