using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Text;

namespace OpaDotNet.Wasm.GoCompat;

/// <summary>
/// Port of Go's <c>processExtensions</c>. Dotnet classes are not used because they support only some of the extensions
/// and what they accept depends on the platform.
/// </summary>
internal static class X509ExtensionsReader
{
    // Position is the value of https://pkg.go.dev/crypto/x509#ExtKeyUsage.
    private static readonly string[] KnownKeyUsages =
    [
        "2.5.29.37.0", // Any
        "1.3.6.1.5.5.7.3.1", // ServerAuth
        "1.3.6.1.5.5.7.3.2", // ClientAuth
        "1.3.6.1.5.5.7.3.3", // CodeSigning
        "1.3.6.1.5.5.7.3.4", // EmailProtection
        "1.3.6.1.5.5.7.3.5", // IPSECEndSystem
        "1.3.6.1.5.5.7.3.6", // IPSECTunnel
        "1.3.6.1.5.5.7.3.7", // IPSECUser
        "1.3.6.1.5.5.7.3.8", // TimeStamping
        "1.3.6.1.5.5.7.3.9", // OCSPSigning
        "1.3.6.1.4.1.311.10.3.3", // MicrosoftServerGatedCrypto
        "2.16.840.1.113730.4.1", // NetscapeServerGatedCrypto
        "1.3.6.1.4.1.311.2.1.22", // MicrosoftCommercialCodeSigning
        "1.3.6.1.4.1.311.61.1.1", // MicrosoftKernelCodeSigning
    ];

    /// <summary>
    /// Reads extensions and sets fields of the certificate which depend on them.
    /// </summary>
    /// <exception cref="CryptographicException">Extension is malformed.</exception>
    /// <exception cref="AsnContentException">Extension is malformed.</exception>
    /// <exception cref="FormatException">Extension contains malformed URI or unsupported OID.</exception>
    public static void Read(AsnReader extensions, X509CertJson cert)
    {
        var known = new HashSet<string>(StringComparer.Ordinal);

        while (extensions.HasData)
        {
            var extension = X509RawExtension.Read(extensions);

            if (!known.Add(extension.Oid))
                throw new CryptographicException($"Certificate contains duplicate extension with OID '{extension.Oid}'");

            var json = extension.ToJson();
            (cert.Extensions ??= []).Add(json);

            if (!Process(extension, cert) && extension.Critical)
                (cert.UnhandledCriticalExtensions ??= []).Add(json.Id!);
        }
    }

    /// <returns><c>false</c> if extension is unknown or has unsupported contents.</returns>
    private static bool Process(X509RawExtension extension, X509CertJson cert)
    {
        var reader = new AsnReader(extension.Value, AsnEncodingRules.DER);

        switch (extension.Oid)
        {
            case "2.5.29.14":
                EnsureNotCritical(extension);
                cert.SubjectKeyId = Convert.ToBase64String(reader.ReadOctetString());
                return true;

            case "2.5.29.15":
                cert.KeyUsage = ReadKeyUsage(reader);
                return true;

            case X509AlternativeNames.Oid:
                var names = X509AlternativeNames.Read(extension.Value);
                cert.DnsNames = names.DnsNames;
                cert.EmailAddresses = names.EmailAddresses;
                cert.IpAddresses = names.IpAddresses;
                cert.Uris = names.Uris;
                cert.UriStrings = names.UriStrings;
                return !names.IsEmpty;

            case "2.5.29.19":
                ReadBasicConstraints(reader, cert);
                return true;

            case "2.5.29.30":
                return ReadNameConstraints(reader, extension.Critical, cert);

            case "2.5.29.31":
                cert.CrlDistributionPoints = ReadCrlDistributionPoints(reader);
                return true;

            case "2.5.29.32":
                ReadPolicies(reader, cert);
                return true;

            case "2.5.29.33":
                cert.PolicyMappings = ReadPolicyMappings(reader);
                return true;

            case "2.5.29.35":
                EnsureNotCritical(extension);
                cert.AuthorityKeyId = ReadAuthorityKeyId(reader);
                return true;

            case "2.5.29.36":
                ReadPolicyConstraints(reader, cert);
                return true;

            case "2.5.29.37":
                ReadExtendedKeyUsages(reader, cert);
                return true;

            case "2.5.29.54":
                cert.InhibitAnyPolicy = ReadInt64(reader, Asn1Tag.Integer);
                cert.InhibitAnyPolicyZero = cert.InhibitAnyPolicy == 0;
                return true;

            case "1.3.6.1.5.5.7.1.1":
                EnsureNotCritical(extension);
                ReadAuthorityInfoAccess(reader, cert);
                return true;

            default:
                return false;
        }
    }

    private static void EnsureNotCritical(X509RawExtension extension)
    {
        if (extension.Critical)
            throw new CryptographicException($"Extension '{extension.Oid}' is incorrectly marked critical");
    }

    private static int ReadKeyUsage(AsnReader reader)
    {
        var bits = reader.ReadBitString(out _);
        var result = 0;

        // In ASN.1 the first bit is the most significant one.
        for (var i = 0; i < Math.Min(9, bits.Length * 8); i++)
        {
            if ((bits[i / 8] & (0x80 >> (i % 8))) != 0)
                result |= 1 << i;
        }

        return result;
    }

    private static void ReadBasicConstraints(AsnReader reader, X509CertJson cert)
    {
        var constraints = reader.ReadSequence();

        cert.BasicConstraintsValid = true;
        cert.IsCa = IsNext(constraints, Asn1Tag.Boolean) && constraints.ReadBoolean();
        cert.MaxPathLen = -1;

        if (IsNext(constraints, Asn1Tag.Integer))
        {
            cert.MaxPathLen = ReadInt64(constraints, Asn1Tag.Integer);

            if (cert.MaxPathLen < 0)
                throw new CryptographicException("Invalid basic constraints");
        }

        cert.MaxPathLenZero = cert.MaxPathLen == 0;
    }

    private static bool ReadNameConstraints(AsnReader reader, bool isCritical, X509CertJson cert)
    {
        var permittedTag = ContextTag(0, true);
        var excludedTag = ContextTag(1, true);

        var constraints = reader.ReadSequence();
        reader.ThrowIfNotEmpty();

        var permitted = IsNext(constraints, permittedTag) ? constraints.ReadSequence(permittedTag) : null;
        var excluded = IsNext(constraints, excludedTag) ? constraints.ReadSequence(excludedTag) : null;
        constraints.ThrowIfNotEmpty();

        if (permitted is not { HasData: true } && excluded is not { HasData: true })
            throw new CryptographicException("Empty name constraints extension");

        var permittedNames = NameConstraints.Read(permitted);
        var excludedNames = NameConstraints.Read(excluded);

        cert.PermittedDnsDomainsCritical = isCritical;
        cert.PermittedDnsDomains = permittedNames.DnsDomains;
        cert.PermittedIpRanges = permittedNames.IpRanges;
        cert.PermittedEmailAddresses = permittedNames.EmailAddresses;
        cert.PermittedUriDomains = permittedNames.UriDomains;
        cert.ExcludedDnsDomains = excludedNames.DnsDomains;
        cert.ExcludedIpRanges = excludedNames.IpRanges;
        cert.ExcludedEmailAddresses = excludedNames.EmailAddresses;
        cert.ExcludedUriDomains = excludedNames.UriDomains;

        return !permittedNames.HasUnknown && !excludedNames.HasUnknown;
    }

    private static List<string>? ReadCrlDistributionPoints(AsnReader reader)
    {
        List<string>? result = null;
        var points = reader.ReadSequence();

        while (points.HasData)
        {
            var point = points.ReadSequence();

            if (!IsNext(point, ContextTag(0, true)))
                continue;

            // Go supports only full names.
            var names = point.ReadSequence(ContextTag(0, true)).ReadSequence(ContextTag(0, true));

            while (IsNext(names, ContextTag(6)))
                (result ??= []).Add(ReadUtf8(names));
        }

        return result;
    }

    private static void ReadPolicies(AsnReader reader, X509CertJson cert)
    {
        var policies = reader.ReadSequence();
        cert.PolicyIdentifiers = [];

        while (policies.HasData)
        {
            var oid = policies.ReadSequence().ReadObjectIdentifier();

            if (cert.Policies?.Contains(oid) == true)
                throw new CryptographicException($"Duplicate certificate policy '{oid}'");

            (cert.Policies ??= []).Add(oid);

            // Go skips OIDs with components which don't fit into int32.
            if (GoCompatExtensions.TryParseOid(oid, out var components))
                cert.PolicyIdentifiers.Add(components);
        }
    }

    private static List<X509PolicyMappingJson>? ReadPolicyMappings(AsnReader reader)
    {
        List<X509PolicyMappingJson>? result = null;
        var mappings = reader.ReadSequence();

        while (mappings.HasData)
        {
            var mapping = mappings.ReadSequence();

            (result ??= []).Add(
                new()
                {
                    IssuerDomainPolicy = mapping.ReadObjectIdentifier(),
                    SubjectDomainPolicy = mapping.ReadObjectIdentifier(),
                }
                );
        }

        return result;
    }

    private static string? ReadAuthorityKeyId(AsnReader reader)
    {
        var identifier = reader.ReadSequence();
        return IsNext(identifier, ContextTag(0)) ? Convert.ToBase64String(identifier.ReadOctetString(ContextTag(0))) : null;
    }

    private static void ReadPolicyConstraints(AsnReader reader, X509CertJson cert)
    {
        var constraints = reader.ReadSequence();

        if (IsNext(constraints, ContextTag(0)))
        {
            cert.RequireExplicitPolicy = ReadInt64(constraints, ContextTag(0));
            cert.RequireExplicitPolicyZero = cert.RequireExplicitPolicy == 0;
        }

        if (IsNext(constraints, ContextTag(1)))
        {
            cert.InhibitPolicyMapping = ReadInt64(constraints, ContextTag(1));
            cert.InhibitPolicyMappingZero = cert.InhibitPolicyMapping == 0;
        }
    }

    private static void ReadExtendedKeyUsages(AsnReader reader, X509CertJson cert)
    {
        var usages = reader.ReadSequence();

        while (usages.HasData)
        {
            var oid = usages.ReadObjectIdentifier();
            var usage = Array.IndexOf(KnownKeyUsages, oid);

            if (usage >= 0)
                (cert.ExtKeyUsage ??= []).Add(usage);
            else
                (cert.UnknownExtKeyUsage ??= []).Add(GoCompatExtensions.ParseOid(oid));
        }
    }

    private static void ReadAuthorityInfoAccess(AsnReader reader, X509CertJson cert)
    {
        var descriptions = reader.ReadSequence();

        while (descriptions.HasData)
        {
            var description = descriptions.ReadSequence();
            var method = description.ReadObjectIdentifier();

            if (!IsNext(description, ContextTag(6)))
                continue;

            var uri = ReadUtf8(description);

            switch (method)
            {
                case "1.3.6.1.5.5.7.48.1":
                    (cert.OcspServer ??= []).Add(uri);
                    break;

                case "1.3.6.1.5.5.7.48.2":
                    (cert.IssuingCertificateUrl ??= []).Add(uri);
                    break;
            }
        }
    }

    private static Asn1Tag ContextTag(int value, bool isConstructed = false)
        => new(TagClass.ContextSpecific, value, isConstructed);

    private static bool IsNext(AsnReader reader, Asn1Tag tag) => reader.HasData && reader.PeekTag() == tag;

    private static long ReadInt64(AsnReader reader, Asn1Tag tag)
        => reader.TryReadInt64(out var result, tag) ? result : throw new CryptographicException("Number is too large");

    private static string ReadUtf8(AsnReader reader) => Encoding.UTF8.GetString(reader.ReadAnyValue().Content.Span);

    private sealed record NameConstraints
    {
        public List<string>? DnsDomains { get; private set; }

        public List<X509IpRangeJson>? IpRanges { get; private set; }

        public List<string>? EmailAddresses { get; private set; }

        public List<string>? UriDomains { get; private set; }

        public bool HasUnknown { get; private set; }

        public static NameConstraints Read(AsnReader? subtrees)
        {
            var result = new NameConstraints();

            while (subtrees is { HasData: true })
            {
                var (tag, content) = subtrees.ReadSequence().ReadAnyValue();

                if (tag == ContextTag(1))
                    (result.EmailAddresses ??= []).Add(ReadEmail(content.Span));
                else if (tag == ContextTag(2))
                    (result.DnsDomains ??= []).Add(ReadDomain(content.Span));
                else if (tag == ContextTag(6))
                    (result.UriDomains ??= []).Add(ReadUriDomain(content.Span));
                else if (tag == ContextTag(7))
                    (result.IpRanges ??= []).Add(X509IpRangeJson.Read(content.Span));
                else
                    result.HasUnknown = true;
            }

            return result;
        }

        private static string ReadDomain(ReadOnlySpan<byte> content)
        {
            var result = content.ReadAscii();
            return X509DomainName.IsValid(result, true) ? result : throw Error(result);
        }

        private static string ReadEmail(ReadOnlySpan<byte> content)
        {
            var result = content.ReadAscii();

            // Either a mailbox or a domain.
            var isValid = result.Contains('@') ? X509DomainName.IsValidMailbox(result) : X509DomainName.IsValid(result, true);
            return isValid ? result : throw Error(result);
        }

        private static string ReadUriDomain(ReadOnlySpan<byte> content)
        {
            var result = ReadDomain(content);
            return X509HostnameExtensions.IsIpAddress(result) ? throw Error(result) : result;
        }

        private static CryptographicException Error(string constraint) => new($"Failed to parse name constraint '{constraint}'");
    }
}