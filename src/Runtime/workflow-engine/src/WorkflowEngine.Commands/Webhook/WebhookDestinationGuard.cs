using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace WorkflowEngine.Commands.Webhook;

/// <summary>
/// Enforces the <see cref="WebhookSettings"/> destination policy. <see cref="Validate"/> rejects disallowed
/// URIs at enqueue time; <see cref="ConnectAsync"/> re-checks every address a host resolves to at connect
/// time, so DNS names (including ones that change between enqueue and execution) cannot reach a blocked address.
/// </summary>
public static class WebhookDestinationGuard
{
    /// <summary>
    /// Checks the scheme, host allowlist, the address range of IP literals, and rejects internal host names
    /// (single-label names such as container/service names, <c>localhost</c>, <c>.local</c>, <c>.internal</c>) of
    /// <paramref name="uri"/>. Returns <c>null</c> when allowed, otherwise the reason it is refused.
    /// </summary>
    public static string? Validate(Uri uri, WebhookSettings settings)
    {
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            return $"Webhook uri scheme '{uri.Scheme}' is not allowed; use http or https";

        var host = uri.IdnHost;
        if (settings.AllowedHosts.Count > 0 && !IsHostInAllowlist(host, settings.AllowedHosts))
            return $"Webhook host '{host}' is not in the allowed hosts list";

        if (settings.AllowPrivateNetworks)
            return null;

        if (IPAddress.TryParse(uri.HostNameType == UriHostNameType.IPv6 ? host.Trim('[', ']') : host, out var ip))
        {
            return IsBlockedAddress(ip) ? $"Webhook host '{host}' is a non-public address and is not allowed" : null;
        }

        if (IsInternalHostName(host))
            return $"Webhook host '{host}' is an internal host name and is not allowed";

        return null;
    }

    /// <summary>
    /// <see cref="SocketsHttpHandler.ConnectCallback"/> implementation: resolves the host, refuses the
    /// connection if any resolved address is non-public (unless <see cref="WebhookSettings.AllowPrivateNetworks"/>),
    /// and otherwise connects to the vetted addresses only.
    /// </summary>
    /// <exception cref="WebhookDestinationBlockedException">The destination is refused by the policy.</exception>
    public static async ValueTask<Stream> ConnectAsync(
        SocketsHttpConnectionContext context,
        WebhookSettings settings,
        CancellationToken cancellationToken
    )
    {
        var host = context.DnsEndPoint.Host;
        IPAddress[] addresses = IPAddress.TryParse(host.Trim('[', ']'), out var literal)
            ? [literal]
            : await Dns.GetHostAddressesAsync(host, cancellationToken);

        if (addresses.Length == 0)
            throw new SocketException((int)SocketError.HostNotFound);

        if (!settings.AllowPrivateNetworks && addresses.Any(IsBlockedAddress))
            throw new WebhookDestinationBlockedException(
                $"Webhook host '{host}' resolves to a non-public address and is not allowed"
            );

        Socket? socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        try
        {
            socket.NoDelay = true;
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
            var stream = new NetworkStream(socket, ownsSocket: true);
            socket = null;
            return stream;
        }
        finally
        {
            socket?.Dispose();
        }
    }

    /// <summary>
    /// Whether <paramref name="address"/> is loopback, private, link-local, shared (CGNAT), multicast,
    /// unspecified, reserved, or another range that must not be reachable from caller-supplied webhooks.
    /// IPv4-mapped, IPv4-compatible and NAT64 IPv6 addresses are judged by their embedded IPv4 address.
    /// </summary>
    public static bool IsBlockedAddress(IPAddress address)
    {
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.IsIPv4MappedToIPv6)
                return IsBlockedIPv4(address.MapToIPv4());

            var bytes = address.GetAddressBytes();
            if (IsNat64OrIPv4Compatible(bytes))
                return IsBlockedIPv4(new IPAddress(bytes.AsSpan(12, 4)));

            return IsBlockedIPv6(address, bytes);
        }

        return address.AddressFamily != AddressFamily.InterNetwork || IsBlockedIPv4(address);
    }

    private static bool IsBlockedIPv4(IPAddress address)
    {
        var b = address.GetAddressBytes();
        return b[0] switch
        {
            0 => true, // 0.0.0.0/8 "this network"
            10 => true, // 10.0.0.0/8 private
            100 => b[1] >= 64 && b[1] <= 127, // 100.64.0.0/10 shared address space (CGNAT)
            127 => true, // 127.0.0.0/8 loopback
            169 => b[1] == 254, // 169.254.0.0/16 link-local, incl. cloud metadata endpoints
            172 => b[1] >= 16 && b[1] <= 31, // 172.16.0.0/12 private
            192 => (b[1] == 168) // 192.168.0.0/16 private
                || (b[1] == 0 && (b[2] == 0 || b[2] == 2)) // 192.0.0.0/24 IETF, 192.0.2.0/24 TEST-NET-1
                || (b[1] == 88 && b[2] == 99), // 192.88.99.0/24 6to4 relay
            198 => (b[1] == 18 || b[1] == 19) // 198.18.0.0/15 benchmarking
                || (b[1] == 51 && b[2] == 100), // 198.51.100.0/24 TEST-NET-2
            203 => b[1] == 0 && b[2] == 113, // 203.0.113.0/24 TEST-NET-3
            >= 224 => true, // 224.0.0.0/4 multicast, 240.0.0.0/4 reserved, broadcast
            _ => false,
        };
    }

    private static bool IsBlockedIPv6(IPAddress address, byte[] bytes) =>
        IPAddress.IPv6Loopback.Equals(address)
        || IPAddress.IPv6None.Equals(address)
        || address.IsIPv6LinkLocal
        || address.IsIPv6SiteLocal
        || address.IsIPv6Multicast
        || (bytes[0] & 0xFE) == 0xFC // fc00::/7 unique local
        || (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0D && bytes[3] == 0xB8) // 2001:db8::/32 documentation
        || (bytes[0] == 0x20 && bytes[1] == 0x02) // 2002::/16 6to4, embeds an arbitrary IPv4 address
        || (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x00 && bytes[3] == 0x00); // 2001::/32 Teredo

    private static bool IsNat64OrIPv4Compatible(byte[] bytes)
    {
        // 64:ff9b::/96 well-known NAT64 prefix
        bool nat64 =
            bytes[0] == 0x00
            && bytes[1] == 0x64
            && bytes[2] == 0xFF
            && bytes[3] == 0x9B
            && bytes.AsSpan(4, 8).IndexOfAnyExcept((byte)0) < 0;

        // ::/96 deprecated IPv4-compatible (also covers :: and ::1 via the IPv4 0.0.0.0/8 rule)
        bool compatible = bytes.AsSpan(0, 12).IndexOfAnyExcept((byte)0) < 0;

        return nat64 || compatible;
    }

    private static readonly string[] _internalHostSuffixes =
    [
        ".localhost",
        ".local",
        ".internal",
        ".lan",
        ".home.arpa",
    ];

    private static bool IsInternalHostName(string host)
    {
        var name = host.TrimEnd('.');
        return !name.Contains('.', StringComparison.Ordinal)
            || _internalHostSuffixes.Any(suffix => name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsHostInAllowlist(string host, IEnumerable<string> allowedHosts)
    {
        foreach (var entry in allowedHosts)
        {
            if (string.IsNullOrWhiteSpace(entry))
                continue;

            var allowed = entry.Trim();
            if (allowed.StartsWith("*.", StringComparison.Ordinal))
            {
                if (host.EndsWith(allowed[1..], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            else if (host.Equals(allowed, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
