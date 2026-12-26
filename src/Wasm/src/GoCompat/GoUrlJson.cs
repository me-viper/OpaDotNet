using System.Net;
using System.Net.Sockets;

namespace OpaDotNet.Wasm.GoCompat;

/// <summary>
/// https://pkg.go.dev/net/url#URL.
/// </summary>
[PublicAPI]
internal sealed record GoUrlJson
{
    public string Scheme { get; private set; } = string.Empty;

    public string Opaque { get; private set; } = string.Empty;

    // Go doesn't expose user name and password.
    public object? User { get; private set; }

    public string Host { get; private set; } = string.Empty;

    public string Path { get; private set; } = string.Empty;

    public string Fragment { get; private set; } = string.Empty;

    public string RawQuery { get; private set; } = string.Empty;

    public string RawPath { get; private set; } = string.Empty;

    public string RawFragment { get; private set; } = string.Empty;

    public bool ForceQuery { get; private set; }

    public bool OmitHost { get; private set; }

    /// <summary>
    /// Port of https://pkg.go.dev/net/url#Parse.
    /// </summary>
    /// <param name="url">ASCII string.</param>
    /// <exception cref="FormatException">URL is malformed.</exception>
    public static GoUrlJson Parse(string url)
    {
        var result = new GoUrlJson();

        var fragmentIndex = url.IndexOf('#');
        var rest = fragmentIndex < 0 ? url : url[..fragmentIndex];

        if (rest.Any(char.IsControl))
            throw new FormatException("net/url: invalid control character in URL");

        if (rest == "*")
            result.Path = "*";
        else
            result.ParseHierarchy(rest);

        if (fragmentIndex >= 0)
            (result.Fragment, result.RawFragment) = GoUrl.SetFragment(url[(fragmentIndex + 1)..]);

        return result;
    }

    private void ParseHierarchy(string url)
    {
        (Scheme, var rest) = SplitScheme(url);

        var queryIndex = rest.IndexOf('?');

        if (queryIndex >= 0)
        {
            RawQuery = rest[(queryIndex + 1)..];
            ForceQuery = RawQuery.Length == 0;
            rest = rest[..queryIndex];
        }

        if (!rest.StartsWith('/'))
        {
            if (Scheme.Length > 0)
            {
                Opaque = rest;
                return;
            }

            if (rest.Split('/')[0].Contains(':'))
                throw new FormatException("first path segment in URL cannot contain colon");
        }

        if (rest.StartsWith("//", StringComparison.Ordinal)
            && (Scheme.Length > 0 || !rest.StartsWith("///", StringComparison.Ordinal)))
        {
            var pathIndex = rest.IndexOf('/', 2);
            var authority = pathIndex < 0 ? rest[2..] : rest[2..pathIndex];
            rest = pathIndex < 0 ? string.Empty : rest[pathIndex..];

            ParseAuthority(authority);
        }
        else if (Scheme.Length > 0)
            OmitHost = true;

        (Path, RawPath) = GoUrl.SetPath(rest);
    }

    private static (string Scheme, string Remaining) SplitScheme(string url)
    {
        for (var i = 0; i < url.Length; i++)
        {
            var c = url[i];

            if (char.IsAsciiLetter(c))
                continue;

            if (c == ':')
            {
                if (i == 0)
                    throw new FormatException("missing protocol scheme");

                return (url[..i].ToLowerInvariant(), url[(i + 1)..]);
            }

            if (i == 0 || !(char.IsAsciiDigit(c) || c is '+' or '-' or '.'))
                break;
        }

        return (string.Empty, url);
    }

    private void ParseAuthority(string authority)
    {
        var userLength = authority.LastIndexOf('@');

        Host = ParseHost(authority[(userLength + 1)..]);

        if (userLength < 0)
            return;

        var user = authority[..userLength];

        if (!GoUrl.IsValidUserinfo(user))
            throw new FormatException("net/url: invalid userinfo");

        // Go unescapes user name and password separately, so escape sequence can't have a colon inside.
        foreach (var part in user.Split(':', 2))
            GoUrl.UnescapePath(part);

        User = new object();
    }

    private string ParseHost(string host)
    {
        var bracketIndex = host.LastIndexOf('[');

        if (bracketIndex > 0)
            throw new FormatException("invalid IP-literal");

        if (bracketIndex == 0)
            return ParseIpLiteral(host);

        // Go requires the port to be separated by the only colon just for http and https.
        var portIndex = Scheme is "http" or "https" ? host.IndexOf(':') : host.LastIndexOf(':');

        if (portIndex >= 0)
            ValidatePort(host[portIndex..]);

        return GoUrl.UnescapeHost(host, false);
    }

    private static string ParseIpLiteral(string host)
    {
        var end = host.LastIndexOf(']');

        if (end < 0)
            throw new FormatException("missing ']' in host");

        var port = host[(end + 1)..];
        ValidatePort(port);

        var address = host[1..end];
        var zoneIndex = address.IndexOf("%25", StringComparison.Ordinal);

        address = zoneIndex < 0
            ? GoUrl.UnescapeHost(address, false)
            : GoUrl.UnescapeHost(address[..zoneIndex], false) + GoUrl.UnescapeHost(address[zoneIndex..], true);

        // Dotnet supports only zones known to the operating system. Go supports any but it can't be empty.
        var zoneSeparator = address.IndexOf('%');
        var ip = zoneSeparator >= 0 && zoneSeparator < address.Length - 1 ? address[..zoneSeparator] : address;

        if (ip.AsSpan().ContainsAny("%[]")
            || !IPAddress.TryParse(ip, out var parsed)
            || parsed.AddressFamily != AddressFamily.InterNetworkV6)
        {
            throw new FormatException("invalid host");
        }

        return $"[{address}]{port}";
    }

    private static void ValidatePort(string port)
    {
        if (!GoUrl.IsValidOptionalPort(port))
            throw new FormatException($"invalid port \"{port}\" after host");
    }
}