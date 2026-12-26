using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;

namespace OpaDotNet.Wasm.GoCompat;

internal static class GoIpAddress
{
    /// <summary>
    /// Formats IP address from a certificate. Unlike Go, dotnet uses IPv4 notation for some of IPv6 addresses.
    /// </summary>
    /// <exception cref="CryptographicException">Address is malformed.</exception>
    public static string ToString(ReadOnlySpan<byte> address)
    {
        if (address.Length == 4)
            return new IPAddress(address).ToString();

        if (address.Length != 16)
            throw new CryptographicException($"Cannot parse IP address of length {address.Length}");

        if (new IPAddress(address).IsIPv4MappedToIPv6)
            throw new CryptographicException("IPv4-mapped IPv6 addresses are not allowed");

        var groups = new ushort[8];

        for (var i = 0; i < groups.Length; i++)
            groups[i] = BinaryPrimitives.ReadUInt16BigEndian(address[(i * 2)..]);

        // The first of the longest runs of zeros is replaced with '::'.
        var zerosStart = 0;
        var zerosLength = 1;

        for (var i = 0; i < groups.Length; i++)
        {
            var end = i;

            while (end < groups.Length && groups[end] == 0)
                end++;

            if (end - i > zerosLength)
                (zerosStart, zerosLength) = (i, end - i);
        }

        if (zerosLength < 2)
            return Join(groups);

        return $"{Join(groups[..zerosStart])}::{Join(groups[(zerosStart + zerosLength)..])}";
    }

    private static string Join(ushort[] groups)
        => string.Join(':', groups.Select(p => p.ToString("x", CultureInfo.InvariantCulture)));
}