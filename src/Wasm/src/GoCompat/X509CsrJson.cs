using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Serialization;

namespace OpaDotNet.Wasm.GoCompat;

/// <summary>
/// https://pkg.go.dev/crypto/x509#CertificateRequest.
/// </summary>
[PublicAPI]
internal sealed record X509CsrJson
{
    public required string Raw { get; init; }

    public required string RawTBSCertificateRequest { get; init; }

    public required string RawSubjectPublicKeyInfo { get; init; }

    public required string RawSubject { get; init; }

    public required string RawSignatureAlgorithm { get; init; }

    public int Version { get; init; }

    public required string Signature { get; init; }

    public int SignatureAlgorithm { get; init; }

    public int PublicKeyAlgorithm { get; init; }

    public object? PublicKey { get; init; }

    public required X500DnJson Subject { get; init; }

    public List<X509CsrAttributeJson>? Attributes { get; init; }

    public List<X509ExtJson>? Extensions { get; init; }

    // Used by Go only to create requests.
    public object? ExtraExtensions => null;

    [JsonPropertyName("DNSNames")]
    public List<string>? DnsNames { get; init; }

    public List<string>? EmailAddresses { get; init; }

    [JsonPropertyName("IPAddresses")]
    public List<string>? IpAddresses { get; init; }

    [JsonPropertyName("URIs")]
    public List<GoUrlJson>? Uris { get; init; }

    // CertificateRequest is not used because it supports only some of the public key algorithms.
    /// <exception cref="CryptographicException">Request is malformed.</exception>
    /// <exception cref="AsnContentException">Request is malformed.</exception>
    /// <exception cref="FormatException">Request contains malformed URI or unsupported OID.</exception>
    public static X509CsrJson Parse(ReadOnlyMemory<byte> der)
    {
        var reader = new AsnReader(der, AsnEncodingRules.DER);
        var request = reader.ReadSequence();
        reader.ThrowIfNotEmpty();

        var rawInfo = request.ReadEncodedValue();
        var info = new AsnReader(rawInfo, AsnEncodingRules.DER).ReadSequence();

        if (!info.TryReadInt32(out var version))
            throw new CryptographicException("Invalid version of the certificate request");

        var rawSubject = info.ReadEncodedValue();
        var rawPublicKey = info.ReadEncodedValue();

        var attributes = ReadAttributes(info.ReadSetOf(true, new Asn1Tag(TagClass.ContextSpecific, 0, true)));
        var extensions = ReadExtensions(attributes);
        var names = extensions.Find(p => p.Oid == X509AlternativeNames.Oid) is { } extension
            ? X509AlternativeNames.Read(extension.Value)
            : null;

        var rawAlgorithm = request.ReadEncodedValue();
        var publicKey = X509PublicKeyJson.Read(rawPublicKey);

        return new()
        {
            Raw = Convert.ToBase64String(der.Span),
            RawTBSCertificateRequest = Convert.ToBase64String(rawInfo.Span),
            RawSubjectPublicKeyInfo = Convert.ToBase64String(rawPublicKey.Span),
            RawSubject = Convert.ToBase64String(rawSubject.Span),
            RawSignatureAlgorithm = Convert.ToBase64String(rawAlgorithm.Span),
            Version = version,
            Signature = Convert.ToBase64String(request.ReadBitString(out _)),
            SignatureAlgorithm = X509SignatureAlgorithm.Read(rawAlgorithm),
            PublicKeyAlgorithm = publicKey.Algorithm,
            PublicKey = publicKey.Key,
            Subject = X500DnJson.ToJson(new X500DistinguishedName(rawSubject.Span)),
            Attributes = NullIfEmpty(attributes.Select(X509CsrAttributeJson.Read).OfType<X509CsrAttributeJson>()),
            Extensions = NullIfEmpty(extensions.Select(p => p.ToJson())),
            DnsNames = names?.DnsNames,
            EmailAddresses = names?.EmailAddresses,
            IpAddresses = names?.IpAddresses,
            Uris = names?.Uris,
        };
    }

    private static List<ReadOnlyMemory<byte>> ReadAttributes(AsnReader reader)
    {
        var result = new List<ReadOnlyMemory<byte>>();

        while (reader.HasData)
            result.Add(reader.ReadEncodedValue());

        return result;
    }

    private static List<X509RawExtension> ReadExtensions(List<ReadOnlyMemory<byte>> attributes)
    {
        const string extensionRequest = "1.2.840.113549.1.9.14";

        var result = new List<X509RawExtension>();

        foreach (var attribute in attributes)
        {
            AsnReader values;

            // Malformed attributes are ignored.
            try
            {
                var reader = new AsnReader(attribute, AsnEncodingRules.DER).ReadSequence();

                if (reader.ReadObjectIdentifier() != extensionRequest)
                    continue;

                values = reader.ReadSetOf(true);
            }
            catch (AsnContentException)
            {
                continue;
            }

            if (!values.HasData)
                continue;

            var extensions = values.ReadSequence();

            while (extensions.HasData)
            {
                var extension = X509RawExtension.Read(extensions);

                if (result.Exists(p => p.Oid == extension.Oid))
                    throw new CryptographicException("Certificate request contains duplicate requested extensions");

                result.Add(extension);
            }
        }

        return result;
    }

    private static List<T>? NullIfEmpty<T>(IEnumerable<T> source) => source.ToList() is { Count: > 0 } result ? result : null;
}