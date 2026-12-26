using System.Formats.Asn1;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace OpaDotNet.Wasm.GoCompat;

/// <summary>
/// Subset of https://pkg.go.dev/crypto/x509/pkix#Name.
/// </summary>
[PublicAPI]
internal record X500DnJson
{
    public string CommonName { get; set; } = string.Empty;

    public string SerialNumber { get; set; } = string.Empty;

    public List<string>? Country { get; set; }

    public List<string>? Organization { get; set; }

    public List<string>? OrganizationalUnit { get; set; }

    public List<string>? Locality { get; set; }

    public List<string>? Province { get; set; }

    public List<string>? StreetAddress { get; set; }

    public List<string>? PostalCode { get; set; }

    public List<X509NamesJson>? Names { get; set; }

    // Used by Go only to create certificates.
    public object? ExtraNames => null;

    // X500DistinguishedName.EnumerateRelativeDistinguishedNames is not used because it can't read multivalued RDNs.
    public static X500DnJson ToJson(X500DistinguishedName dn)
    {
        var result = new X500DnJson();
        var names = new AsnReader(dn.RawData, AsnEncodingRules.BER).ReadSequence();

        while (names.HasData)
        {
            var attributes = names.ReadSetOf(true);

            while (attributes.HasData)
            {
                var attribute = attributes.ReadSequence();
                var type = attribute.ReadObjectIdentifier();
                var (tag, content) = attribute.ReadAnyValue();

                result.Add(type, ReadString(tag, content.Span));
            }
        }

        return result;
    }

    private void Add(string type, string? value)
    {
        Names ??= [];
        Names.Add(new() { Type = GoCompatExtensions.ParseOid(type), Value = value });

        if (value == null)
            return;

        switch (type)
        {
            case "2.5.4.3":
                CommonName = value;
                break;
            case "2.5.4.5":
                SerialNumber = value;
                break;
            case "2.5.4.6":
                (Country ??= []).Add(value);
                break;
            case "2.5.4.7":
                (Locality ??= []).Add(value);
                break;
            case "2.5.4.8":
                (Province ??= []).Add(value);
                break;
            case "2.5.4.9":
                (StreetAddress ??= []).Add(value);
                break;
            case "2.5.4.10":
                (Organization ??= []).Add(value);
                break;
            case "2.5.4.11":
                (OrganizationalUnit ??= []).Add(value);
                break;
            case "2.5.4.17":
                (PostalCode ??= []).Add(value);
                break;
        }
    }

    // AsnReader is not used for strings because it rejects characters which are common in the wild and allowed by Go,
    // e.g. '*' in PrintableString.
    public static string? ReadString(Asn1Tag tag, ReadOnlySpan<byte> content)
    {
        if (tag.TagClass != TagClass.Universal)
            return null;

        switch ((UniversalTagNumber)tag.TagValue)
        {
            case UniversalTagNumber.UTF8String:
                return Encoding.UTF8.GetString(content);

            case UniversalTagNumber.PrintableString:
            case UniversalTagNumber.IA5String:
            case UniversalTagNumber.NumericString:
            case UniversalTagNumber.T61String:
                return Encoding.Latin1.GetString(content);

            case UniversalTagNumber.BMPString:
                // Go strips the terminator.
                if (content.EndsWith("\0\0"u8))
                    content = content[..^2];

                return Encoding.BigEndianUnicode.GetString(content);

            default:
                return null;
        }
    }
}