using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace OpaDotNet.Wasm.GoCompat;

internal static class GoCompatExtensions
{
    public static BigIntJson? ToJson(this byte[]? num)
    {
        return num == null ? null : new BigIntJson(new(num, true, true));
    }

    // Go doesn't support OID components which don't fit into int32 either.
    /// <exception cref="FormatException">OID is not supported.</exception>
    public static int[] ParseOid(string oid)
        => TryParseOid(oid, out var result) ? result : throw new FormatException($"Unsupported OID '{oid}'");

    public static bool TryParseOid(string oid, [MaybeNullWhen(false)] out int[] result)
    {
        var parts = oid.Split('.');
        result = new int[parts.Length];

        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out result[i]))
            {
                result = null;
                return false;
            }
        }

        // The first two components are encoded as a single number which has to fit as well.
        if (result is not [2, > int.MaxValue - 80, ..])
            return true;

        result = null;
        return false;
    }

    /// <summary>
    /// Reads next value of any type.
    /// </summary>
    public static (Asn1Tag Tag, ReadOnlyMemory<byte> Content) ReadAnyValue(this AsnReader reader)
    {
        var value = reader.ReadEncodedValue();
        var tag = AsnDecoder.ReadEncodedValue(value.Span, reader.RuleSet, out var offset, out var length, out _);
        return (tag, value.Slice(offset, length));
    }

    /// <summary>
    /// Converts contents of IA5String.
    /// </summary>
    /// <exception cref="CryptographicException">String is not ASCII.</exception>
    public static string ReadAscii(this ReadOnlySpan<byte> content)
        => Ascii.IsValid(content) ? Encoding.ASCII.GetString(content) : throw new CryptographicException("Invalid IA5String");
}