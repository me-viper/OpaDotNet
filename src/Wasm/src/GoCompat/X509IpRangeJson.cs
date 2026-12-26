using System.Security.Cryptography;
using System.Text.Json.Serialization;

namespace OpaDotNet.Wasm.GoCompat;

/// <summary>
/// https://pkg.go.dev/net#IPNet.
/// </summary>
[PublicAPI]
internal sealed record X509IpRangeJson
{
    [JsonPropertyName("IP")]
    public required string Ip { get; init; }

    public required string Mask { get; init; }

    /// <exception cref="CryptographicException">Range is malformed.</exception>
    public static X509IpRangeJson Read(ReadOnlySpan<byte> range)
    {
        if (range.Length is not (8 or 32))
            throw new CryptographicException($"IP constraint contains value of length {range.Length}");

        var mask = range[(range.Length / 2)..];

        if (!IsValidMask(mask))
            throw new CryptographicException("IP constraint contains invalid mask");

        return new()
        {
            Ip = GoIpAddress.ToString(range[..(range.Length / 2)]),
            Mask = Convert.ToBase64String(mask),
        };
    }

    // Ones followed by zeros.
    private static bool IsValidMask(ReadOnlySpan<byte> mask)
    {
        var rest = mask.TrimStart((byte)0xff);

        if (rest.IsEmpty)
            return true;

        var inverted = (byte)~rest[0];
        return (inverted & (inverted + 1)) == 0 && !rest[1..].ContainsAnyExcept((byte)0);
    }
}