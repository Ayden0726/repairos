using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using WorkshopOS.Client.Models;

namespace WorkshopOS.Client.Services;

public sealed record DiscoveredServer(
    string Url,
    string ShopName,
    bool SetupNeeded,
    string? PairingCode = null,
    string? Version = null,
    string? ApiCompatibility = null,
    int? ResponseMs = null);

public static class ServerDiscovery
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    public const int DefaultPort = ClientBrand.DefaultApiPort;
    public const int DefaultDiscoveryPort = ClientBrand.DefaultDiscoveryPort;
    private const string DiscoverMagic = "WOS-DISCOVER";
    private const string OfferMagic = "WOS-OFFER";

    public static string NormalizeUrl(string? raw)
    {
        var value = (raw ?? "").Trim();
        if (string.IsNullOrWhiteSpace(value)) return ClientBrand.DefaultServerUrl;

        // Bracketed IPv6 without scheme: [fd12::1]:4781
        if (value.StartsWith('[') && !value.Contains("://", StringComparison.Ordinal))
            value = "http://" + value;

        if (!value.Contains("://", StringComparison.Ordinal))
        {
            // Bare host or host:port — default to http.
            value = "http://" + value;
        }

        value = value.TrimEnd('/');
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
            throw new InvalidOperationException($"Invalid server address: {raw}");

        if (uri.Scheme is not ("http" or "https"))
            throw new InvalidOperationException("Server address must use http:// or https://");

        // Only inject default API port when the URI used the scheme default (no explicit port).
        // Do not rewrite HTTPS :443 to 4781.
        if (uri.IsDefaultPort)
        {
            value = $"{uri.Scheme}://{uri.Host}:{DefaultPort}";
            if (!string.IsNullOrEmpty(uri.AbsolutePath) && uri.AbsolutePath != "/")
                value += uri.AbsolutePath.TrimEnd('/');
        }
        else
        {
            value = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        }
        return value;
    }

    public static bool TryNormalizeUrl(string? raw, out string url, out string? error)
    {
        try
        {
            url = NormalizeUrl(raw);
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            url = ClientBrand.DefaultServerUrl;
            error = ex.Message;
            return false;
        }
    }

    public static string NormalizePairingCode(string? raw)
    {
        var value = (raw ?? "").Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(value)) return "";
        var token = value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[0];
        token = token.Replace(" ", "");
        if (!token.StartsWith("WOS-", StringComparison.Ordinal) && token.Length == 4)
            token = "WOS-" + token;
        return token;
    }

    public static async Task<DiscoveredServer?> ProbeAsync(string url, TimeSpan timeout)
    {
        if (!TryNormalizeUrl(url, out var normalized, out _)) return null;
        url = normalized;
        var started = Environment.TickCount64;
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
            var shop = string.IsNullOrWhiteSpace(health.ShopName) ? "Workshop" : health.ShopName!;
            return new DiscoveredServer(
                url,
                shop,
                health.SetupNeeded,
                health.PairingCode,
                health.Version,
                health.ApiCompatibility,
                (int)Math.Max(0, Environment.TickCount64 - started));
        }
        catch
        {
            return null;
        }
    }

    public static async Task<DiscoveryDto?> GetDiscoveryAsync(string url, TimeSpan timeout)
    {
        if (!TryNormalizeUrl(url, out var normalized, out _)) return null;
        url = normalized;
        try
        {
            using var http = new HttpClient { Timeout = timeout };
            using var response = await http.GetAsync($"{url}/api/discovery");
            if (!response.IsSuccessStatusCode) return null;
            await using var stream = await response.Content.ReadAsStreamAsync();
            return await JsonSerializer.DeserializeAsync<DiscoveryDto>(stream, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Primary discovery: UDP broadcast/unicast to DISCOVERY_PORT, then verify via /health.</summary>
    public static async Task<IReadOnlyList<DiscoveredServer>> UdpDiscoverAsync(
        TimeSpan budget,
        int discoveryPort = DefaultDiscoveryPort,
        CancellationToken ct = default)
    {
        var found = new ConcurrentDictionary<string, DiscoveredServer>(StringComparer.OrdinalIgnoreCase);
        var payload = Encoding.UTF8.GetBytes($"{DiscoverMagic} {ClientBrand.Version}");
        using var udp = new UdpClient();
        udp.EnableBroadcast = true;
        udp.Client.ReceiveTimeout = Math.Max(200, (int)budget.TotalMilliseconds);

        try
        {
            await udp.SendAsync(payload, payload.Length, new IPEndPoint(IPAddress.Broadcast, discoveryPort));
        }
        catch
        {
            /* broadcast may fail on some adapters */
        }

        foreach (var ip in LocalIpv4Addresses().Take(8))
        {
            try
            {
                var bytes = ip.GetAddressBytes();
                if (bytes.Length != 4) continue;
                var subnetBroadcast = new IPAddress(new byte[] { bytes[0], bytes[1], bytes[2], 255 });
                await udp.SendAsync(payload, payload.Length, new IPEndPoint(subnetBroadcast, discoveryPort));
            }
            catch { /* ignore */ }
        }

        // Also poke localhost.
        try { await udp.SendAsync(payload, payload.Length, new IPEndPoint(IPAddress.Loopback, discoveryPort)); }
        catch { /* ignore */ }

        var deadline = DateTime.UtcNow + budget;
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            var remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero) break;
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(remaining);
                var result = await udp.ReceiveAsync(cts.Token);
                var text = Encoding.UTF8.GetString(result.Buffer);
                foreach (var hint in ParseOffer(text))
                {
                    var verified = await ProbeAsync(hint, TimeSpan.FromSeconds(1.2));
                    if (verified is not null) found[verified.Url] = verified;
                }
            }
            catch (OperationCanceledException) { break; }
            catch { /* keep listening */ }
        }

        return found.Values
            .OrderBy(s => s.Url.Contains("127.0.0.1") ? 0 : 1)
            .ThenBy(s => s.ResponseMs ?? 9999)
            .ThenBy(s => s.Url)
            .ToList();
    }

    public static async Task<DiscoveredServer?> FindByPairingCodeAsync(string pairingCode, TimeSpan budget, CancellationToken ct = default)
    {
        var want = NormalizePairingCode(pairingCode);
        if (string.IsNullOrWhiteSpace(want)) return null;

        var found = await ScanLanAsync(budget, ct);
        foreach (var server in found)
        {
            if (string.Equals(NormalizePairingCode(server.PairingCode), want, StringComparison.OrdinalIgnoreCase))
                return server;
            var discovery = await GetDiscoveryAsync(server.Url, TimeSpan.FromMilliseconds(800));
            if (discovery is not null &&
                string.Equals(NormalizePairingCode(discovery.PairingCode), want, StringComparison.OrdinalIgnoreCase))
                return new DiscoveredServer(server.Url, discovery.ShopName, discovery.SetupNeeded, discovery.PairingCode);
        }

        var local = await GetDiscoveryAsync(ClientBrand.DefaultServerUrl, TimeSpan.FromSeconds(2));
        if (local is not null &&
            string.Equals(NormalizePairingCode(local.PairingCode), want, StringComparison.OrdinalIgnoreCase))
        {
            var url = local.SuggestedUrls?.FirstOrDefault(u => !string.IsNullOrWhiteSpace(u))
                      ?? ClientBrand.DefaultServerUrl;
            return new DiscoveredServer(url, local.ShopName, local.SetupNeeded, local.PairingCode);
        }

        return null;
    }

    /// <summary>UDP first, then controlled TCP scan fallback.</summary>
    public static async Task<IReadOnlyList<DiscoveredServer>> ScanLanAsync(TimeSpan budget, CancellationToken ct = default)
    {
        var found = new ConcurrentDictionary<string, DiscoveredServer>(StringComparer.OrdinalIgnoreCase);

        var udpBudget = TimeSpan.FromMilliseconds(Math.Min(2500, Math.Max(800, budget.TotalMilliseconds * 0.45)));
        foreach (var server in await UdpDiscoverAsync(udpBudget, DefaultDiscoveryPort, ct))
            found[server.Url] = server;

        var local = await ProbeAsync(ClientBrand.DefaultServerUrl, TimeSpan.FromMilliseconds(600));
        if (local is not null) found[local.Url] = local;

        if (ct.IsCancellationRequested)
            return found.Values.OrderBy(s => s.Url).ToList();

        var ranges = LocalIpv4ScanTargets().Take(3).ToList();
        if (ranges.Count == 0) return found.Values.OrderBy(s => s.Url).ToList();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(budget);
        using var gate = new SemaphoreSlim(32);
        var tasks = new List<Task>();
        foreach (var (ip, port) in ranges.SelectMany(r => ExpandRange(r)))
        {
            tasks.Add(ProbeHostAsync(ip, port, found, gate, cts.Token));
        }

        try { await Task.WhenAll(tasks); }
        catch (OperationCanceledException) { /* budget */ }

        return found.Values
            .OrderBy(s => s.Url.Contains("127.0.0.1") ? 0 : 1)
            .ThenBy(s => s.ResponseMs ?? 9999)
            .ThenBy(s => s.Url)
            .ToList();
    }

    private static IEnumerable<string> ParseOffer(string text)
    {
        text = (text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(text)) yield break;
        if (text.StartsWith(OfferMagic, StringComparison.OrdinalIgnoreCase))
            text = text[OfferMagic.Length..].Trim();
        OfferDto? offer = null;
        try { offer = JsonSerializer.Deserialize<OfferDto>(text, JsonOptions); }
        catch { yield break; }
        if (offer is null) yield break;
        if (!string.IsNullOrWhiteSpace(offer.Service)
            && !string.Equals(offer.Service, "workshop-os", StringComparison.OrdinalIgnoreCase))
            yield break;
        if (offer.Urls is { Count: > 0 })
        {
            foreach (var u in offer.Urls.Where(u => !string.IsNullOrWhiteSpace(u)))
                yield return u!;
            yield break;
        }
        if (!string.IsNullOrWhiteSpace(offer.Url))
            yield return offer.Url!;
    }

    private static async Task ProbeHostAsync(
        string ip,
        int port,
        ConcurrentDictionary<string, DiscoveredServer> found,
        SemaphoreSlim gate,
        CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return;
        await gate.WaitAsync(ct);
        try
        {
            using var tcp = new TcpClient();
            var connect = tcp.ConnectAsync(ip, port);
            var completed = await Task.WhenAny(connect, Task.Delay(350, ct));
            if (completed != connect || !tcp.Connected) return;
        }
        catch { return; }
        finally { gate.Release(); }

        var server = await ProbeAsync($"http://{ip}:{port}", TimeSpan.FromMilliseconds(900));
        if (server is not null) found[server.Url] = server;
    }

    private static IEnumerable<(string Ip, int Port)> ExpandRange(ScanRange range)
    {
        // Cap scan size — never blast huge subnets.
        var maxHosts = Math.Min(range.HostCount, 128);
        for (var i = 0; i < maxHosts; i++)
        {
            var host = range.StartHost + i;
            if (host is < 1 or > 254) continue;
            yield return ($"{range.Prefix}.{host}", range.Port);
        }
    }

    private static IEnumerable<ScanRange> LocalIpv4ScanTargets()
    {
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            var name = nic.Name ?? "";
            if (name.Contains("vEthernet", StringComparison.OrdinalIgnoreCase)
                || name.Contains("WSL", StringComparison.OrdinalIgnoreCase)
                || name.Contains("Docker", StringComparison.OrdinalIgnoreCase)
                || name.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (var address in nic.GetIPProperties().UnicastAddresses)
            {
                if (address.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                var bytes = address.Address.GetAddressBytes();
                if (bytes.Length != 4 || bytes[0] == 127) continue;
                // Prefer /24-sized scans; for longer prefixes still scan last octet only.
                var prefixLen = address.PrefixLength;
                if (prefixLen is < 24 or > 30) prefixLen = 24;
                var hostBits = 32 - prefixLen;
                var hostCount = Math.Min((1 << hostBits) - 2, 254);
                yield return new ScanRange($"{bytes[0]}.{bytes[1]}.{bytes[2]}", 1, hostCount, DefaultPort);
            }
        }
    }

    private static IEnumerable<IPAddress> LocalIpv4Addresses()
    {
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            foreach (var address in nic.GetIPProperties().UnicastAddresses)
            {
                if (address.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                if (IPAddress.IsLoopback(address.Address)) continue;
                yield return address.Address;
            }
        }
    }

    private sealed record ScanRange(string Prefix, int StartHost, int HostCount, int Port);

    private sealed class HealthDto
    {
        public bool Ok { get; set; }
        public string? Service { get; set; }
        public string? ShopName { get; set; }
        public string? PairingCode { get; set; }
        public bool SetupNeeded { get; set; }
        public string? Version { get; set; }
        public string? ApiCompatibility { get; set; }
    }

    private sealed class OfferDto
    {
        public string? Service { get; set; }
        public string? Url { get; set; }
        public List<string>? Urls { get; set; }
        public int? ApiPort { get; set; }
        public string? Version { get; set; }
    }
}
