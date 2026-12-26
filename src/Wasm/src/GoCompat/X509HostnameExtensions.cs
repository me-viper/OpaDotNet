using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace OpaDotNet.Wasm.GoCompat;

internal static class X509HostnameExtensions
{
    /// <summary>
    /// Port of https://pkg.go.dev/crypto/x509#Certificate.VerifyHostname.
    /// </summary>
    /// <remarks>
    /// <see cref="X509Certificate2.MatchesHostname"/> is not used because it throws for names it considers invalid and
    /// has different rules for them.
    /// </remarks>
    public static bool MatchesGoHostname(this X509Certificate2 cert, string host)
    {
        var names = cert.Extensions.OfType<X509SubjectAlternativeNameExtension>().ToArray();
        var candidateIp = host.Length >= 3 && host[0] == '[' && host[^1] == ']' ? host[1..^1] : host;

        if (TryParseIp(candidateIp, out var ip))
            return names.SelectMany(p => p.EnumerateIPAddresses()).Any(p => p.MapToIPv6().Equals(ip.MapToIPv6()));

        var isValidHost = IsValidHostname(host, false);

        return names.SelectMany(p => p.EnumerateDnsNames())
            .Any(p => isValidHost && IsValidHostname(p, true) ? MatchPattern(p, host) : MatchExactly(p, host));
    }

    public static bool IsIpAddress(string value) => !value.Contains('%') && TryParseIp(value, out _);

    private static bool TryParseIp(string value, [MaybeNullWhen(false)] out IPAddress result)
    {
        // Go ignores IPv6 zone but it can't be empty.
        var zoneIndex = value.Contains(':') ? value.IndexOf('%') : -1;

        if (zoneIndex >= 0 && zoneIndex < value.Length - 1)
            value = value[..zoneIndex];

        // Unlike Go, dotnet supports brackets and shortened, octal or hex IPv4 addresses.
        if (value.AsSpan().ContainsAny("%[]") || !IPAddress.TryParse(value, out result))
        {
            result = null;
            return false;
        }

        return result.AddressFamily != AddressFamily.InterNetwork
            || string.Equals(result.ToString(), value, StringComparison.Ordinal);
    }

    private static bool IsValidHostname(string host, bool isPattern)
    {
        if (!isPattern)
            host = TrimTrailingDot(host);

        if (host is "" or "*")
            return false;

        var parts = host.Split('.');

        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];

            if (isPattern && i == 0 && part == "*")
                continue;

            if (part.Length == 0 || part[0] == '-' || !part.All(p => char.IsAsciiLetterOrDigit(p) || p is '-' or '_'))
                return false;
        }

        return true;
    }

    private static bool MatchPattern(string pattern, string host)
    {
        var patternParts = pattern.Split('.');
        var hostParts = TrimTrailingDot(host).Split('.');

        if (patternParts.Length != hostParts.Length)
            return false;

        for (var i = 0; i < patternParts.Length; i++)
        {
            if (i == 0 && patternParts[i] == "*")
                continue;

            if (!Ascii.EqualsIgnoreCase(patternParts[i], hostParts[i]))
                return false;
        }

        return true;
    }

    private static bool MatchExactly(string a, string b)
    {
        if (a is "" or "." || b is "" or ".")
            return false;

        // DNS names in certificates are always ASCII.
        return Ascii.EqualsIgnoreCase(a, b);
    }

    private static string TrimTrailingDot(string host) => host.EndsWith('.') ? host[..^1] : host;
}