using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace OpaDotNet.Wasm.GoCompat;

internal static class GoCompatExtensions
{
    public static BigIntJson? ToJson(this byte[]? num)
    {
        return num == null ? null : new BigIntJson(new(num, true, true));
    }

    // Go doesn't support OID components which don't fit into int32 either.
    public static int[]? ToIntArray(this Oid? oid) => oid?.Value == null ? null : ParseOid(oid.Value);

    public static int[] ParseOid(string oid) => oid.Split('.')
        .Select(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var result)
                ? result
                : throw new FormatException($"Unsupported OID '{oid}'")
            )
        .ToArray();

    /// <summary>
    /// Reads next value of any type.
    /// </summary>
    public static (Asn1Tag Tag, ReadOnlyMemory<byte> Content) ReadAnyValue(this AsnReader reader)
    {
        var value = reader.ReadEncodedValue();
        var tag = AsnDecoder.ReadEncodedValue(value.Span, reader.RuleSet, out var offset, out var length, out _);
        return (tag, value.Slice(offset, length));
    }

    public static byte[] GetX509Signature(this X509Certificate2 certificate)
    {
        var signedData = certificate.RawDataMemory;
        AsnDecoder.ReadSequence(
            signedData.Span,
            AsnEncodingRules.BER,
            out var offset,
            out var length,
            out _
            );

        var certificateSpan = signedData.Span[offset..(offset + length)];
        AsnDecoder.ReadSequence(
            certificateSpan,
            AsnEncodingRules.BER,
            out var tbsOffset,
            out var tbsLength,
            out _
            );

        var offsetSpan = certificateSpan[(tbsOffset + tbsLength)..];
        AsnDecoder.ReadSequence(
            offsetSpan,
            AsnEncodingRules.BER,
            out var algOffset,
            out var algLength,
            out _
            );

        return AsnDecoder.ReadBitString(
            offsetSpan[(algOffset + algLength)..],
            AsnEncodingRules.BER,
            out _,
            out _
            );
    }
}