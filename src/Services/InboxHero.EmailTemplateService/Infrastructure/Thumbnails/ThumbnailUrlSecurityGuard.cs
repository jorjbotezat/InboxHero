namespace InboxHero.EmailTemplateService.Infrastructure.Thumbnails;

public static class ThumbnailUrlSecurityGuard
{
    private const string DataImagePrefix = "data:image/";

    public static bool IsAllowedRequestUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        if (string.Equals(url, "about:blank", StringComparison.OrdinalIgnoreCase)
            || url.StartsWith(DataImagePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return TryParseAllowedHttpUri(url, out _);
    }

    public static async Task<bool> IsAllowedUrlWithDnsAsync(
        string? url,
        Func<string, CancellationToken, Task<IPAddress[]>>? dnsResolver = null,
        CancellationToken ct = default)
    {
        if (!IsAllowedRequestUrl(url))
        {
            return false;
        }

        if (string.Equals(url, "about:blank", StringComparison.OrdinalIgnoreCase)
            || url!.StartsWith(DataImagePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!TryParseAllowedHttpUri(url, out var uri))
        {
            return false;
        }

        var host = uri.DnsSafeHost;
        if (IPAddress.TryParse(host, out var literalIp))
        {
            return !IsBlockedIpAddress(literalIp);
        }

        return await ResolvesToPublicAddressesAsync(host, dnsResolver ?? DefaultDnsResolverAsync, ct);
    }

    public static bool IsBlockedIpAddress(IPAddress ipAddress)
    {
        ArgumentNullException.ThrowIfNull(ipAddress);

        if (ipAddress.IsIPv4MappedToIPv6)
        {
            return IsBlockedIpAddress(ipAddress.MapToIPv4());
        }

        return ipAddress.AddressFamily switch
        {
            AddressFamily.InterNetwork => IsBlockedIpv4(ipAddress.GetAddressBytes()),
            AddressFamily.InterNetworkV6 => IsBlockedIpv6(ipAddress),
            _ => true
        };
    }

    public static string DescribeHostForLog(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return "(empty)";
        }

        if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return "data-uri";
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return "(invalid-url)";
        }

        return string.IsNullOrEmpty(uri.Host) ? uri.Scheme : $"{uri.Scheme}://{uri.Host}";
    }

    private static bool TryParseAllowedHttpUri(string url, out Uri uri)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed)
            || (!string.Equals(parsed.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            || string.IsNullOrWhiteSpace(parsed.DnsSafeHost))
        {
            uri = null!;
            return false;
        }

        var host = parsed.DnsSafeHost.TrimEnd('.');
        if (IsBlockedHostName(host)
            || (IPAddress.TryParse(host, out var ip) && IsBlockedIpAddress(ip)))
        {
            uri = null!;
            return false;
        }

        uri = parsed;
        return true;
    }

    private static bool IsBlockedHostName(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase);

    private static async Task<bool> ResolvesToPublicAddressesAsync(
        string host,
        Func<string, CancellationToken, Task<IPAddress[]>> resolver,
        CancellationToken ct)
    {
        try
        {
            var addresses = await resolver(host, ct);
            return addresses.Length > 0 && !addresses.Any(IsBlockedIpAddress);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static Task<IPAddress[]> DefaultDnsResolverAsync(string host, CancellationToken ct) =>
        Dns.GetHostAddressesAsync(host, ct);

    private static bool IsBlockedIpv4(byte[] bytes) =>
        bytes[0] is 0 or 10 or 127
        || (bytes[0] == 100 && bytes[1] is >= 64 and <= 127)
        || (bytes[0] == 169 && bytes[1] == 254)
        || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
        || (bytes[0] == 192 && bytes[1] == 168);

    private static bool IsBlockedIpv6(IPAddress ipAddress)
    {
        if (ipAddress.Equals(IPAddress.IPv6Any)
            || IPAddress.IsLoopback(ipAddress)
            || ipAddress.IsIPv6LinkLocal
            || ipAddress.IsIPv6Multicast
            || ipAddress.IsIPv6SiteLocal)
        {
            return true;
        }

        var bytes = ipAddress.GetAddressBytes();
        return (bytes[0] & 0xFE) == 0xFC
            || (bytes[0] == 0xFE && (bytes[1] & 0xC0) == 0x80)
            || bytes[0] == 0xFF;
    }
}
