using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using GlucoseTaskbarWidget.Models;

namespace GlucoseTaskbarWidget.Services;

/// <summary>Finds a Juggluco-compatible HTTP endpoint on the PC's local IPv4 networks.</summary>
public sealed class JugglucoDiscoveryService
{
    private readonly HttpClient _http;

    public JugglucoDiscoveryService(HttpClient http) => _http = http;

    public async Task<string?> FindAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(settings.BaseUrl, UriKind.Absolute, out var template) ||
            (template.Scheme != Uri.UriSchemeHttp && template.Scheme != Uri.UriSchemeHttps))
            return null;

        var candidates = CandidateUrls(template).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        string? found = null;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        try
        {
            await Parallel.ForEachAsync(candidates,
                new ParallelOptions { MaxDegreeOfParallelism = 48, CancellationToken = stop.Token },
                async (candidate, token) =>
                {
                    using var probeTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    probeTimeout.CancelAfter(TimeSpan.FromMilliseconds(1800));
                    try
                    {
                        var probeSettings = settings.Clone();
                        probeSettings.BaseUrl = candidate;
                        // Never broadcast an API secret to every device on the LAN. Discovery
                        // deliberately uses only unauthenticated valid-reading responses.
                        probeSettings.ApiSecret = string.Empty;
                        var provider = new JugglucoProvider(_http, () => probeSettings);
                        var readings = await provider.GetReadingsAsync(1, probeTimeout.Token);
                        if (readings.Count > 0 && Interlocked.CompareExchange(ref found, candidate, null) is null)
                            stop.Cancel();
                    }
                    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException)
                    {
                        // Most addresses will not host Juggluco; that is expected during discovery.
                    }
                });
        }
        catch (OperationCanceledException) when (found is not null)
        {
            // The remaining probes are cancelled as soon as a valid API response is found.
        }

        return found;
    }

    private static IEnumerable<string> CandidateUrls(Uri template)
    {
        var localAddresses = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                        n.NetworkInterfaceType is not NetworkInterfaceType.Loopback and not NetworkInterfaceType.Tunnel)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(x => x.Address)
            .Where(x => x.AddressFamily == AddressFamily.InterNetwork && IsPrivate(x))
            .Distinct()
            .ToArray();

        // Scan the directly connected /24 for each active private IPv4 interface. This covers
        // normal home LANs without probing enormous corporate/VPN address ranges.
        foreach (var local in localAddresses)
        {
            var bytes = local.GetAddressBytes();
            for (var host = 1; host <= 254; host++)
            {
                if (host == bytes[3]) continue;
                var address = new IPAddress(new byte[] { bytes[0], bytes[1], bytes[2], (byte)host });
                var builder = new UriBuilder(template) { Host = address.ToString() };
                yield return builder.Uri.GetLeftPart(UriPartial.Authority) + template.AbsolutePath.TrimEnd('/');
            }
        }
    }

    private static bool IsPrivate(IPAddress address)
    {
        var b = address.GetAddressBytes();
        return b[0] == 10 ||
               (b[0] == 172 && b[1] is >= 16 and <= 31) ||
               (b[0] == 192 && b[1] == 168);
    }
}
