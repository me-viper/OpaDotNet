using System.Formats.Asn1;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Serialization;

namespace OpaDotNet.Wasm.GoCompat;

// GoLang X509 certs are completely different form dotnet implementation in terms of properties being exposed.
// It's not an attempt to be 100% compatible rather trying to return something at least remotely similar to
// https://pkg.go.dev/crypto/x509#Certificate.
[PublicAPI]
internal record X509CertJson
{
    public int Version { get; set; }

    public DateTime NotAfter { get; set; }

    public DateTime NotBefore { get; set; }

    public X500DnJson? Issuer { get; set; }

    public X500DnJson? Subject { get; set; }

    [JsonPropertyName("DNSNames")]
    public List<string>? DnsNames { get; set; }

    public List<string>? EmailAddresses { get; set; }

    [JsonPropertyName("IsCA")]
    public bool IsCa { get; set; }

    public long MaxPathLen { get; set; }

    public bool MaxPathLenZero { get; set; }

    public int KeyUsage { get; set; }

    public string? SubjectKeyId { get; set; }

    public string? AuthorityKeyId { get; set; }

    public BigIntJson? SerialNumber { get; set; }

    public string? Signature { get; set; }

    public string? Raw { get; set; }

    public string? RawSubject { get; set; }

    public string? RawSubjectPublicKeyInfo { get; set; }

    public string? RawTBSCertificate { get; set; }

    public string? RawSignatureAlgorithm { get; set; }

    public int SignatureAlgorithm { get; set; }

    public int PublicKeyAlgorithm { get; set; }

    public object? PublicKey { get; set; }

    public string? RawIssuer { get; set; }

    public List<X509ExtJson>? Extensions { get; set; }

    // Used by Go only to create certificates.
    public object? ExtraExtensions => null;

    public List<int[]>? UnhandledCriticalExtensions { get; set; }

    public bool BasicConstraintsValid { get; set; }

    public List<int>? ExtKeyUsage { get; set; }

    public List<int[]>? UnknownExtKeyUsage { get; set; }

    [JsonPropertyName("IPAddresses")]
    public List<string>? IpAddresses { get; set; }

    [JsonPropertyName("URIs")]
    public List<GoUrlJson>? Uris { get; set; }

    [JsonPropertyName("OCSPServer")]
    public List<string>? OcspServer { get; set; }

    [JsonPropertyName("IssuingCertificateURL")]
    public List<string>? IssuingCertificateUrl { get; set; }

    [JsonPropertyName("CRLDistributionPoints")]
    public List<string>? CrlDistributionPoints { get; set; }

    [JsonPropertyName("PermittedDNSDomainsCritical")]
    public bool PermittedDnsDomainsCritical { get; set; }

    [JsonPropertyName("PermittedDNSDomains")]
    public List<string>? PermittedDnsDomains { get; set; }

    [JsonPropertyName("PermittedIPRanges")]
    public List<X509IpRangeJson>? PermittedIpRanges { get; set; }

    public List<string>? PermittedEmailAddresses { get; set; }

    [JsonPropertyName("PermittedURIDomains")]
    public List<string>? PermittedUriDomains { get; set; }

    [JsonPropertyName("ExcludedDNSDomains")]
    public List<string>? ExcludedDnsDomains { get; set; }

    [JsonPropertyName("ExcludedIPRanges")]
    public List<X509IpRangeJson>? ExcludedIpRanges { get; set; }

    public List<string>? ExcludedEmailAddresses { get; set; }

    [JsonPropertyName("ExcludedURIDomains")]
    public List<string>? ExcludedUriDomains { get; set; }

    public List<string>? Policies { get; set; }

    public List<int[]>? PolicyIdentifiers { get; set; }

    public List<X509PolicyMappingJson>? PolicyMappings { get; set; }

    public long InhibitAnyPolicy { get; set; }

    public bool InhibitAnyPolicyZero { get; set; }

    public long InhibitPolicyMapping { get; set; }

    public bool InhibitPolicyMappingZero { get; set; }

    public long RequireExplicitPolicy { get; set; }

    public bool RequireExplicitPolicyZero { get; set; }

    public string? Thumbprint { get; set; }

    [JsonPropertyName("URIStrings")]
    public List<string>? UriStrings { get; set; }

    public static X509CertJson ToJson(X509Certificate2 source)
    {
        var result = new X509CertJson
        {
            NotBefore = source.NotBefore.ToUniversalTime(),
            NotAfter = source.NotAfter.ToUniversalTime(),
            Issuer = X500DnJson.ToJson(source.IssuerName),
            Subject = X500DnJson.ToJson(source.SubjectName),
            Version = source.Version,
            SerialNumber = source.SerialNumberBytes.ToArray().ToJson(),
            Raw = Convert.ToBase64String(source.RawData),
            RawSubject = Convert.ToBase64String(source.SubjectName.RawData),
            RawIssuer = Convert.ToBase64String(source.IssuerName.RawData),
            Thumbprint = source.Thumbprint,
        };

        result.ReadCertificate(source.RawDataMemory);

        return result;
    }

    // Reads everything that is not exposed by X509Certificate2 or depends on the platform.
    private void ReadCertificate(ReadOnlyMemory<byte> der)
    {
        var certificate = new AsnReader(der, AsnEncodingRules.DER).ReadSequence();

        var rawInfo = certificate.ReadEncodedValue();
        var info = new AsnReader(rawInfo, AsnEncodingRules.DER).ReadSequence();

        // Version.
        if (info.PeekTag() == new Asn1Tag(TagClass.ContextSpecific, 0, true))
            info.ReadEncodedValue();

        // Serial number.
        info.ReadEncodedValue();

        var rawAlgorithm = info.ReadEncodedValue();

        // Issuer, validity and subject.
        info.ReadEncodedValue();
        info.ReadEncodedValue();
        info.ReadEncodedValue();

        var rawPublicKey = info.ReadEncodedValue();
        var publicKey = X509PublicKeyJson.Read(rawPublicKey);

        // Algorithm.
        certificate.ReadEncodedValue();

        RawTBSCertificate = Convert.ToBase64String(rawInfo.Span);
        RawSignatureAlgorithm = Convert.ToBase64String(rawAlgorithm.Span);
        RawSubjectPublicKeyInfo = Convert.ToBase64String(rawPublicKey.Span);
        SignatureAlgorithm = X509SignatureAlgorithm.Read(rawAlgorithm);
        PublicKeyAlgorithm = publicKey.Algorithm;
        PublicKey = publicKey.Key;
        Signature = Convert.ToBase64String(certificate.ReadBitString(out _));

        var extensionsTag = new Asn1Tag(TagClass.ContextSpecific, 3, true);

        while (info.HasData)
        {
            // Skip unique identifiers of the issuer and the subject.
            if (info.PeekTag() != extensionsTag)
            {
                info.ReadEncodedValue();
                continue;
            }

            X509ExtensionsReader.Read(info.ReadSequence(extensionsTag).ReadSequence(), this);
            break;
        }
    }
}