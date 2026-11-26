using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;

namespace WorkshopOS.Client.Services;

public sealed record DiscoveredServer(string Url, string ShopName, bool SetupNeeded);

public static class ServerDiscovery
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    public const int DefaultPort = 4781;

    public static string NormalizeUrl(string? raw)
    {
        var value = (raw ?? "").Trim();
        if (string.IsNullOrWhiteSpace(value)) return ClientBrand.DefaultServerUrl;
        if (!value.Contains("://", StringComparison.Ordinal)) value = "http://" + value;
        value = value.TrimEnd('/');
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)) return value;
        if ((uri.Scheme == "http" || uri.Scheme == "https") && uri.IsDefaultPort)
            value = $"{uri.Scheme}://{uri.Host}:{DefaultPort}";
        return value.TrimEnd('/');
    }

    public static async Task<DiscoveredServer?> ProbeAsync(string url, TimeSpan timeout)
    {
        url = NormalizeUrl(url);
        try
        {
            using var http = new HttpClient { Timeout = timeout };
            using var response = await http.GetAsync($"{url}/health");
            if (!response.IsSuccessStatusCode) return null;
            await using var stream = await response.Content.ReadAsStreamAsync();
            var health = await JsonSerializer.DeserializeAsync<HealthDto>(stream, JsonOptions);
            if (health?.Ok != true) return null;
            if (!string.IsNullOrWhiteSpace(health.Service) &&
                !string.Equals(health.Service, "workshop-os", StringComparison.OrdinalIgnoreCase))
                return null;
            return new DiscoveredServer(url, string.IsNullOrWhiteSpace(health.ShopName) ? "Workshop OS" : health.ShopName!, health.SetupNeeded);
        }
        catch
        {
            return null;
        }
    }

    public static async Task<IReadOnlyList<DiscoveredServer>> ScanLanAsync(TimeSpan budget, CancellationToken ct = default)
    {
        var found = new ConcurrentDictionary<string, DiscoveredServer>(StringComparer.OrdinalIgnoreCase);
        var local = await ProbeAsync(ClientBrand.DefaultServerUrl, TimeSpan.FromMilliseconds(600));
        if (local is not null) found[local.Url] = local;

        var prefixes = LocalIpv4Prefixes().Take(2).ToList();
        if (prefixes.Count == 0) return found.Values.OrderBy(s => s.Url).ToList();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(budget);
        var tasks = new List<Task>();
        foreach (var prefix in prefixes)
        {
            for (var host = 1; host <= 254; host++)
            {
                var ip = $"{prefix}.{host}";
                tasks.Add(ProbeHostAsync(ip, found, cts.Token));
            }
        }

        try { await Task.WhenAll(tasks); }
        catch (OperationCanceledException) { /* budget reached */ }

        return found.Values
            .OrderBy(s => s.Url.Contains("127.0.0.1") ? 0 : 1)
            .ThenBy(s => s.Url)
            .ToList();
    }

    private static async Task ProbeHostAsync(string ip, ConcurrentDictionary<string, DiscoveredServer> found, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return;
        try
        {
            using var tcp = new TcpClient();
            var connect = tcp.ConnectAsync(ip, DefaultPort);
            var completed = await Task.WhenAny(connect, Task.Delay(180, ct));
            if (completed != connect || !tcp.Connected) return;
        }
        catch { return; }

        var server = await ProbeAsync($"http://{ip}:{DefaultPort}", TimeSpan.FromMilliseconds(700));
        if (server is not null) found[server.Url] = server;
    }

    private static IEnumerable<string> LocalIpv4Prefixes()
    {
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            foreach (var address in nic.GetIPProperties().UnicastAddresses)
            {
                if (address.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                var bytes = address.Address.GetAddressBytes();
                if (bytes.Length != 4) continue;
                if (bytes[0] == 127) continue;
                yield return $"{bytes[0]}.{bytes[1]}.{bytes[2]}";
            }
        }
    }

    private sealed class HealthDto
    {
        public bool Ok { get; set; }
        public string? Service { get; set; }
        public string? ShopName { get; set; }
        public bool SetupNeeded { get; set; }
    }
}
