extern alias Ipn;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Text.Json.Nodes;

using OpaDotNet.Wasm.Rego;

using IPNetwork2 = Ipn::System.Net.IPNetwork2;

namespace OpaDotNet.Wasm;

public partial class DefaultOpaImportsAbi
{
    private record CidrOrIp(IPNetwork2 Net, RegoValue Key)
    {
        private static CidrOrIp Parse(RegoValue value, bool allowIp, RegoValue key)
        {
            var net = value is { Kind: RegoValueKind.Array, Items: [var first, ..] } ? first : value;

            if (net.Kind != RegoValueKind.String)
                throw new FormatException($"Format {value} is not supported");

            return new(ParseNetwork(net.Text, allowIp), key);
        }

        public static CidrOrIp[] ParseAll(RegoValue value, bool allowIp) => value.Kind switch
        {
            RegoValueKind.String => [Parse(value, allowIp, value)],
            RegoValueKind.Array => value.Items.Select((p, i) => Parse(p, allowIp, RegoValue.FromNumber(i))).ToArray(),
            RegoValueKind.Set => value.Members.Select(p => Parse(p, allowIp, p)).ToArray(),
            RegoValueKind.Object => value.Properties.Select(p => Parse(p.Value, allowIp, p.Key)).ToArray(),
            _ => throw new FormatException($"Format {value} is not supported"),
        };
    }

    private static RegoSet<RegoValue[]> CidrContainsMatches(RegoValue cidrs, RegoValue cidrOrIps)
    {
        var x = CidrOrIp.ParseAll(cidrs, false);
        var y = CidrOrIp.ParseAll(cidrOrIps, true);
        var results = new List<RegoValue[]>();

        foreach (var c in x)
        {
            foreach (var t in y)
            {
                if (c.Net.Contains(t.Net))
                    results.Add([c.Key, t.Key]);
            }
        }

        return new(results);
    }

    private static RegoSet<string> CidrExpand(string cidr)
    {
        // OPA requires a prefix length here; a bare IP address is an error.
        if (!cidr.Contains('/') || !IPNetwork2.TryParse(cidr, out var result))
            throw new ArgumentException("Invalid CIDR address", nameof(cidr));

        var r = result.ListIPAddress().Select(p => p.ToString());

        return new RegoSet<string>(r);
    }

    private static bool CidrIsValid(string cidr)
    {
        if (!cidr.Contains('/'))
            return false;

        return IPNetwork2.TryParse(cidr, out _);
    }

    private static object CidrMerge(string[] addresses)
    {
        if (addresses.Length == 0)
            return new JsonArray();

        var nets = addresses.Select(ParseMergeNetwork).ToArray();
        var result = IPNetwork2.Supernet(nets.Select(p => p.Net).ToArray()).Select(p => p.ToString()).ToList();

        // Like OPA, a bare IP that nothing merges with keeps its own address: "10.0.0.1" -> "10.0.0.1/8".
        for (var i = 0; i < nets.Length; i++)
        {
            var (net, ip) = nets[i];

            if (ip == null || nets.Where((_, j) => j != i).Any(p => Touches(net, p.Net)))
                continue;

            var idx = result.IndexOf(net.ToString());

            if (idx >= 0)
                result[idx] = $"{ip}/{net.Cidr}";
        }

        return new RegoSet<string>(result);
    }

    private static bool Touches(IPNetwork2 a, IPNetwork2 b)
    {
        if (a.AddressFamily != b.AddressFamily)
            return false;

        var (aFirst, aLast) = Range(a);
        var (bFirst, bLast) = Range(b);

        // Overlapping or adjacent ranges.
        return aFirst <= bLast + 1 && bFirst <= aLast + 1;
    }

    private static (BigInteger First, BigInteger Last) Range(IPNetwork2 net)
    {
        var bytes = net.Network.GetAddressBytes();
        var first = new BigInteger(bytes, true, true);
        var size = BigInteger.One << (bytes.Length * 8 - net.Cidr);
        return (first, first + size - 1);
    }

    private static RegoSet<string>? LookupIpAddress(string name)
    {
        var result = new List<string>();

        if (IPAddress.TryParse(name, out var ip))
        {
            result.Add(ip.ToString());
            return new(result);
        }

        try
        {
            var ipv4 = Dns.GetHostEntry(name, AddressFamily.Unspecified);
            result.AddRange(ipv4.AddressList.Select(p => p.ToString()));
            return new(result);
        }
        catch (SocketException)
        {
            return null;
        }
    }

    private static (IPNetwork2 Net, IPAddress? Ip) ParseMergeNetwork(string cidr)
    {
        if (IPAddress.TryParse(cidr, out var ip))
        {
            if (ip.IsIPv4MappedToIPv6)
                ip = ip.MapToIPv4();

            if (ip.AddressFamily == AddressFamily.InterNetworkV6)
                throw new FormatException("IPv6 invalid: needs prefix length");

            // OPA uses Go's net.IP.DefaultMask(): the classful mask of the address.
            var first = ip.GetAddressBytes()[0];
            byte prefix = first switch
            {
                < 0x80 => 8,
                < 0xC0 => 16,
                _ => 24,
            };

            return (new IPNetwork2(ip, prefix), ip);
        }

        var net = IPNetwork2.Parse(cidr);

        // Go doesn't distinguish IPv4-mapped IPv6 addresses from IPv4 ones.
        if (net.Network.IsIPv4MappedToIPv6 && net.Cidr >= 96)
            net = new IPNetwork2(net.Network.MapToIPv4(), (byte)(net.Cidr - 96));

        return (net, null);
    }

    private static IPNetwork2 ParseNetwork(string cidrOrIp, bool allowIp)
    {
        if ((allowIp || cidrOrIp.Contains('/')) && TryParseNetwork(cidrOrIp, out var result))
            return result;

        throw new FormatException($"Invalid IP/CIDR format '{cidrOrIp}'");
    }

    private static bool TryParseNetwork(string cidrOrIp, [MaybeNullWhen(false)] out IPNetwork2 result)
    {
        result = null;

        // A bare IP address is a single host, not a network.
        if (IPAddress.TryParse(cidrOrIp, out var ip))
        {
            result = new IPNetwork2(ip, (byte)(ip.GetAddressBytes().Length * 8));
            return true;
        }

        return IPNetwork2.TryParse(cidrOrIp, out result);
    }
}