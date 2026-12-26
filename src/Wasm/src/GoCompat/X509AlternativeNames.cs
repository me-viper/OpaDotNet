using System.Formats.Asn1;
using System.Security.Cryptography;

namespace OpaDotNet.Wasm.GoCompat;

/// <summary>
/// Subject alternative names. Lists are <c>null</c> if there are no names of that type.
/// </summary>
internal sealed record X509AlternativeNames
{
    public const string Oid = "2.5.29.17";

    private const int Email = 1;
    private const int Dns = 2;
    private const int Uri = 6;
    private const int IpAddress = 7;

    public List<string>? EmailAddresses { get; private set; }

    public List<string>? DnsNames { get; private set; }

    public List<GoUrlJson>? Uris { get; private set; }

    public List<string>? UriStrings { get; private set; }

    public List<string>? IpAddresses { get; private set; }

    public bool IsEmpty => EmailAddresses == null && DnsNames == null && Uris == null && IpAddresses == null;

    /// <exception cref="CryptographicException">Extension is malformed.</exception>
    /// <exception cref="AsnContentException">Extension is malformed.</exception>
    /// <exception cref="FormatException">Extension contains malformed URI.</exception>
    public static X509AlternativeNames Read(ReadOnlyMemory<byte> extension)
    {
        var result = new X509AlternativeNames();
        var names = new AsnReader(extension, AsnEncodingRules.DER).ReadSequence();

        while (names.HasData)
        {
            var (tag, content) = names.ReadAnyValue();

            if (tag.TagClass != TagClass.ContextSpecific || tag.IsConstructed)
                continue;

            switch (tag.TagValue)
            {
                case Email:
                    (result.EmailAddresses ??= []).Add(content.Span.ReadAscii());
                    break;

                case Dns:
                    (result.DnsNames ??= []).Add(content.Span.ReadAscii());
                    break;

                case Uri:
                    var source = content.Span.ReadAscii();
                    var uri = GoUrlJson.Parse(source);

                    if (!X509DomainName.IsValid(uri.Host, false))
                        throw new CryptographicException($"Cannot parse URI '{source}': invalid domain");

                    (result.Uris ??= []).Add(uri);
                    (result.UriStrings ??= []).Add(NormalizeUri(source));
                    break;

                case IpAddress:
                    (result.IpAddresses ??= []).Add(GoIpAddress.ToString(content.Span));
                    break;
            }
        }

        return result;
    }

    // Go returns scheme in lower case.
    private static string NormalizeUri(string uri)
    {
        var schemeLength = uri.IndexOf(':');
        return schemeLength < 0 ? uri : string.Concat(uri[..schemeLength].ToLowerInvariant(), uri.AsSpan(schemeLength));
    }
}