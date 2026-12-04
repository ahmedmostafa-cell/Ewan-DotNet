using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace Ewan.Application.RateLimiting;

/// <summary>
/// <c>$request-&gt;ip()</c> after Ewan's TrustProxies middleware (fideloper 4 + Symfony 5 <c>getClientIps</c>), the
/// rate-limit identity on routes without <c>auth:api</c> (design D26). Settings as <c>trustedproxy.proxies</c>: null =
/// trust nothing (today's production), <c>*</c> = trust the immediate caller, else a comma list of IPs/CIDRs. With a
/// trusted caller, every trusted and every invalid <c>X-Forwarded-For</c> entry is dropped and the rightmost remaining
/// one wins (the leftmost trusted one when none remain). Verified against Laravel (tools/compat/proxy-parity-probe.php).
/// </summary>
public static partial class LaravelClientIp
{
    public static string? Resolve(string? remoteAddress, string? forwardedFor, string? trustedProxies)
    {
        if (remoteAddress is null || string.IsNullOrEmpty(trustedProxies))
        {
            return remoteAddress;
        }

        var trusted = trustedProxies is "*" or "**"
            ? [remoteAddress]
            : trustedProxies.Split(',').Select(p => p.Trim()).ToArray();
        if (!IsTrusted(remoteAddress, trusted) || string.IsNullOrEmpty(forwardedFor))
        {
            return remoteAddress;
        }

        var untrusted = new List<string>();
        string? firstTrusted = null;
        foreach (var entry in forwardedFor.Split(',').Select(v => v.Trim()).Append(remoteAddress))
        {
            var ip = StripPort(entry);
            if (!IsValidIp(ip))
            {
                continue;
            }

            if (IsTrusted(ip, trusted))
            {
                firstTrusted ??= ip;
                continue;
            }

            untrusted.Add(ip);
        }

        return untrusted.Count > 0 ? untrusted[^1] : firstTrusted;
    }

    /// <summary>Symfony strips <c>:port</c> from IPv4 entries and <c>[...]:port</c> from IPv6 ones.</summary>
    private static string StripPort(string entry)
    {
        var dot = entry.IndexOf('.', StringComparison.Ordinal);
        if (dot > 0)
        {
            var colon = entry.IndexOf(':', StringComparison.Ordinal);
            return colon > 0 ? entry[..colon] : entry;
        }

        if (entry.StartsWith('['))
        {
            var close = entry.IndexOf(']', 1);
            return close > 0 ? entry[1..close] : entry[1..];
        }

        return entry;
    }

    /// <summary>PHP <c>FILTER_VALIDATE_IP</c>: dotted-quad IPv4 (no leading zeros) or an IPv6 literal.</summary>
    private static bool IsValidIp(string ip) =>
        Ipv4().IsMatch(ip) || (ip.Contains(':', StringComparison.Ordinal) && IPAddress.TryParse(ip, out var v6) && v6.AddressFamily == AddressFamily.InterNetworkV6);

    /// <summary>Symfony <c>IpUtils::checkIp</c> against single addresses and CIDR ranges.</summary>
    private static bool IsTrusted(string ip, string[] trusted)
    {
        if (!IPAddress.TryParse(ip, out var address))
        {
            return false;
        }

        foreach (var proxy in trusted)
        {
            if (proxy.Contains('/', StringComparison.Ordinal)
                ? IPNetwork.TryParse(proxy, out var network) && network.Contains(address)
                : IPAddress.TryParse(proxy, out var single) && single.Equals(address))
            {
                return true;
            }
        }

        return false;
    }

    [GeneratedRegex(@"^(25[0-5]|2[0-4][0-9]|1[0-9][0-9]|[1-9]?[0-9])(\.(25[0-5]|2[0-4][0-9]|1[0-9][0-9]|[1-9]?[0-9])){3}$")]
    private static partial Regex Ipv4();
}
