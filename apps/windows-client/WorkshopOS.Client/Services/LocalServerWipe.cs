namespace WorkshopOS.Client.Services;

/// <summary>
/// Fallback when the local API is an old build without /api/setup/erase.
/// Deletes single-PC PGlite data under common workshop-os folders so setup can run again.
/// The API process must be stopped first or Windows may lock the files.
/// </summary>
public static class LocalServerWipe
{
    public static bool IsLocalUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return true;
        try
        {
            var uri = new Uri(ServerDiscovery.NormalizeUrl(url));
            return uri.Host is "127.0.0.1" or "localhost" or "::1";
        }
        catch
        {
            return url.Contains("127.0.0.1", StringComparison.OrdinalIgnoreCase)
                || url.Contains("localhost", StringComparison.OrdinalIgnoreCase);
        }
    }

    public static IReadOnlyList<string> CandidateDirs()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return new[]
        {
            Path.Combine(home, "workshop-os", "data", "pglite"),
            Path.Combine(home, "workshopos", "data", "pglite"),
            Path.Combine(home, "src", "workshop-os", "data", "pglite"),
            Path.Combine(home, "WorkshopOS", "data", "pglite"),
        };
    }

    public static (bool wiped, string message) TryWipePglite()
    {
        var removed = new List<string>();
        var locked = new List<string>();
        foreach (var dir in CandidateDirs())
        {
            if (!Directory.Exists(dir)) continue;
            try
            {
                Directory.Delete(dir, recursive: true);
                removed.Add(dir);
            }
            catch (Exception ex)
            {
                locked.Add($"{dir} ({ex.Message})");
            }
        }

        if (removed.Count > 0 && locked.Count == 0)
        {
            return (true,
                "Local database folder removed. Restart the API (start-server-windows.ps1), then tap Use this PC.");
        }

        if (locked.Count > 0)
        {
            return (false,
                "Could not delete the database while the API is running. In the server PowerShell window press Ctrl+C, wait until it stops, then tap Erase again.");
        }

        return (false,
            "No local data\\pglite folder found under your user profile. Stop the API, run git pull, start-server-windows.ps1, then tap Erase again.");
    }
}
