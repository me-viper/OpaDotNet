using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Unicode;

namespace OpaDotNet.Wasm.GoCompat;

/// <summary>
/// https://pkg.go.dev/crypto/x509/pkix#AttributeTypeAndValueSET.
/// </summary>
[PublicAPI]
internal sealed record X509CsrAttributeJson
{
    // The last two characters are not allowed by the standard but are accepted by Go.
    private static ReadOnlySpan<byte> PrintableCharacters
        => "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 '()+,-./:=?*&"u8;

    public required int[] Type { get; init; }

    public required List<List<X509CsrAttributeValueJson>> Value { get; init; }

    /// <returns>
    /// <c>null</c> if attribute has different structure, e.g. challenge password. Go ignores such attributes.
    /// </returns>
    public static X509CsrAttributeJson? Read(ReadOnlyMemory<byte> attribute)
    {
        try
        {
            var reader = new AsnReader(attribute, AsnEncodingRules.DER).ReadSequence();
            var type = GoCompatExtensions.ParseOid(reader.ReadObjectIdentifier());
            var sets = reader.ReadSetOf(true);
            var result = new List<List<X509CsrAttributeValueJson>>();

            while (sets.HasData)
            {
                var values = sets.ReadSequence();
                var set = new List<X509CsrAttributeValueJson>();

                while (values.HasData)
                {
                    var value = values.ReadSequence();
                    set.Add(
                        new()
                        {
                            Type = GoCompatExtensions.ParseOid(value.ReadObjectIdentifier()),
                            Value = ReadValue(value),
                        }
                        );
                }

                result.Add(set);
            }

            return new() { Type = type, Value = result };
        }
        catch (Exception ex) when (ex is AsnContentException or CryptographicException or FormatException)
        {
            return null;
        }
    }

    // Port of how https://pkg.go.dev/encoding/asn1#Unmarshal reads values of type any.
    private static object? ReadValue(AsnReader reader)
    {
        var tag = reader.PeekTag();

        if (tag.TagClass != TagClass.Universal || tag.IsConstructed)
        {
            reader.ReadEncodedValue();
            return null;
        }

        switch ((UniversalTagNumber)tag.TagValue)
        {
            case UniversalTagNumber.Boolean:
                return reader.ReadBoolean();

            case UniversalTagNumber.Integer:
                return reader.TryReadInt64(out var number) ? number : throw new CryptographicException("Integer is too large");

            case UniversalTagNumber.BitString:
                var bits = reader.ReadBitString(out var unusedBits);
                return new { Bytes = Convert.ToBase64String(bits), BitLength = bits.Length * 8 - unusedBits };

            case UniversalTagNumber.OctetString:
                return Convert.ToBase64String(reader.ReadOctetString());

            case UniversalTagNumber.ObjectIdentifier:
                return GoCompatExtensions.ParseOid(reader.ReadObjectIdentifier());

            case UniversalTagNumber.UtcTime:
                return FormatTime(reader.ReadUtcTime());

            case UniversalTagNumber.GeneralizedTime:
                return FormatTime(reader.ReadGeneralizedTime());

            default:
                return ReadString(tag, reader.ReadAnyValue().Content.Span);
        }
    }

    // Unlike names, attributes with invalid strings are ignored.
    private static string? ReadString(Asn1Tag tag, ReadOnlySpan<byte> content)
    {
        var isValid = (UniversalTagNumber)tag.TagValue switch
        {
            UniversalTagNumber.UTF8String => Utf8.IsValid(content),
            UniversalTagNumber.IA5String => Ascii.IsValid(content),
            UniversalTagNumber.NumericString => !content.ContainsAnyExcept("0123456789 "u8),
            UniversalTagNumber.PrintableString => !content.ContainsAnyExcept(PrintableCharacters),
            UniversalTagNumber.BMPString => content.Length % 2 == 0,
            _ => true,
        };

        return isValid ? X500DnJson.ReadString(tag, content) : throw new CryptographicException("Invalid string");
    }

    private static string FormatTime(DateTimeOffset time)
        => time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture);
}

[PublicAPI]
internal sealed record X509CsrAttributeValueJson
{
    public required int[] Type { get; init; }

    public required object? Value { get; init; }
}