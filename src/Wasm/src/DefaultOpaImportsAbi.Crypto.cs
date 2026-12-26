using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;

using OpaDotNet.Wasm.GoCompat;

namespace OpaDotNet.Wasm;

public partial class DefaultOpaImportsAbi
{
    private static string HashMd5(string x)
    {
        var bytes = MD5.HashData(Encoding.UTF8.GetBytes(x));
        return BitConverter.ToString(bytes).Replace("-", "").ToLower();
    }

    private static string HashSha1(string x)
    {
        var bytes = SHA1.HashData(Encoding.UTF8.GetBytes(x));
        return BitConverter.ToString(bytes).Replace("-", "").ToLower();
    }

    private static string HashSha256(string x)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(x));
        return BitConverter.ToString(bytes).Replace("-", "").ToLower();
    }

    private static bool HmacEqual(string mac1, string mac2)
    {
        var b1 = Encoding.UTF8.GetBytes(mac1);
        var b2 = Encoding.UTF8.GetBytes(mac2);

        if (b1.Length != b2.Length)
            return false;

        var result = 0;

        for (var i = 0; i < b1.Length; i++)
            result |= b1[i] ^ b2[i];

        return result == 0;
    }

    private static string HmacMd5(string x, string key)
    {
        var bytes = HMACMD5.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(x));
        return BitConverter.ToString(bytes).Replace("-", "").ToLower();
    }

    private static string HmacSha1(string x, string key)
    {
        var bytes = HMACSHA1.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(x));
        return BitConverter.ToString(bytes).Replace("-", "").ToLower();
    }

    private static string HmacSha256(string x, string key)
    {
        var bytes = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(x));
        return BitConverter.ToString(bytes).Replace("-", "").ToLower();
    }

    private static string HmacSha512(string x, string key)
    {
        var bytes = HMACSHA512.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(x));
        return BitConverter.ToString(bytes).Replace("-", "").ToLower();
    }

    internal record CertValidationResult(bool IsValid, X509CertJson[] Cert);

    private static object[] X509ParseAndVerifyCertificates(string certs)
        => X509ParseAndVerifyCertificates(certs, () => X509VerifyOptions.Default);

    private static object[] X509ParseAndVerifyCertificatesWithOptions(string certs, JsonNode? options)
    {
        if (options is not JsonObject optionsObject)
            throw new OpaBuiltinException(OpaBuiltinException.Type, "Verification options should be an object");

        return X509ParseAndVerifyCertificates(certs, () => X509VerifyOptions.Parse(optionsObject));
    }

    // Like in OPA, options are not validated if certificates are malformed.
    private static object[] X509ParseAndVerifyCertificates(string certs, Func<X509VerifyOptions> getOptions)
    {
        X509Certificate2Collection? parsed = null;

        try
        {
            parsed = X509ParseInternal(certs);

            // OPA rejects malformed certificates even if they are not a part of the chain.
            var certsJson = parsed.ToDictionary<X509Certificate2, object, X509CertJson>(
                p => p,
                X509CertJson.ToJson,
                ReferenceEqualityComparer.Instance
                );

            var chain = X509Verify(parsed, getOptions());

            if (chain != null)
                return [true, chain.Select(p => certsJson[p]).ToArray()];
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or AsnContentException or ArgumentException)
        {
            // OPA reports malformed input as failed verification rather than as built-in error.
        }
        finally
        {
            DisposeAll(parsed);
        }

        return [false, Array.Empty<object>()];
    }

    private static void DisposeAll(X509Certificate2Collection? certs)
    {
        if (certs == null)
            return;

        foreach (var cert in certs)
            cert.Dispose();
    }

    private static X509CertJson[] X509ParseCertificates(string certs)
    {
        X509Certificate2Collection? parsed = null;

        try
        {
            parsed = X509ParseInternal(certs);
            return parsed.Select(X509CertJson.ToJson).ToArray();
        }
        finally
        {
            DisposeAll(parsed);
        }
    }

    private static X509Certificate2Collection X509ParseInternal(ReadOnlySpan<char> certs)
    {
        var chain = new X509Certificate2Collection();

        try
        {
            if (IsRawPem(certs))
            {
                ImportCertificatesFromPem(chain, certs);
                return chain;
            }

            ReadOnlySpan<byte> decoded = Convert.FromBase64String(certs.ToString());

            if (IsRawPem(decoded))
                ImportCertificatesFromPem(chain, Encoding.UTF8.GetString(decoded));
            else
                ImportCertificatesFromDer(chain, decoded);

            return chain;
        }
        catch
        {
            DisposeAll(chain);
            throw;
        }
    }

    private static void ImportCertificatesFromPem(X509Certificate2Collection result, ReadOnlySpan<char> pem)
    {
        var remaining = pem;

        while (PemEncoding.TryFind(remaining, out var fields))
        {
            var label = remaining[fields.Label];

            if (label is not "CERTIFICATE")
                throw new FormatException($"PEM block type is '{label}', expected CERTIFICATE");

            remaining = remaining[fields.Location.End..];
        }

        result.ImportFromPem(pem);
    }

    // DER chain is just a number of concatenated certificates.
    private static void ImportCertificatesFromDer(X509Certificate2Collection result, ReadOnlySpan<byte> der)
    {
        while (!der.IsEmpty)
        {
            AsnDecoder.ReadEncodedValue(der, AsnEncodingRules.DER, out _, out _, out var length);
            result.Add(X509CertificateLoader.LoadCertificate(der[..length]));
            der = der[length..];
        }
    }

    /// <summary>
    /// Verifies certificates the way OPA does: the first one is the trust anchor, the last one is the leaf,
    /// everything in between are intermediates.
    /// </summary>
    /// <returns>Verified chain starting from the leaf or <c>null</c> if verification fails.</returns>
    private static List<X509Certificate2>? X509Verify(X509Certificate2Collection certs, X509VerifyOptions options)
    {
        if (certs.Count <= 1)
            return null;

        var anchor = certs[0];
        var leaf = certs[^1];

        if (!string.IsNullOrEmpty(options.DnsName) && !leaf.MatchesGoHostname(options.DnsName))
            return null;

        var now = options.CurrentTime ?? DateTime.UtcNow;

        using var validator = new X509Chain();

        validator.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        validator.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        validator.ChainPolicy.VerificationTime = now.ToLocalTime();

        // Certificates are not trusted, so they must not be able to trigger network requests.
        validator.ChainPolicy.DisableCertificateDownloads = true;

        for (var i = 1; i < certs.Count - 1; i++)
            validator.ChainPolicy.ExtraStore.Add(certs[i]);

        var isRootAnchor = anchor.SubjectName.RawData.AsSpan().SequenceEqual(anchor.IssuerName.RawData);

        if (isRootAnchor)
            validator.ChainPolicy.CustomTrustStore.Add(anchor);
        else
        {
            // Unlike Go, dotnet can't use an intermediate as the trust anchor. Chain with unknown root is allowed here
            // because BuildVerifiedChain requires it to end with the anchor.
            validator.ChainPolicy.ExtraStore.Add(anchor);
            validator.ChainPolicy.VerificationFlags = X509VerificationFlags.AllowUnknownCertificateAuthority;
        }

        if (!validator.Build(leaf))
            return null;

        var chain = BuildVerifiedChain(validator, certs);

        if (chain == null)
            return null;

        // Windows ignores name constraints if chain doesn't end with a root, so it's not possible to tell if they are met.
        if (!isRootAnchor && chain.Any(HasNameConstraints))
            return null;

        // OpenSSL doesn't check validity period of the trust anchor which is not self-signed.
        if (!chain.All(p => p.NotBefore.ToUniversalTime() <= now && now <= p.NotAfter.ToUniversalTime()))
            return null;

        // Signature of the trust anchor is irrelevant.
        if (!chain.Take(chain.Count - 1).All(HasSecureSignatureAlgorithm))
            return null;

        return AllowsAnyKeyUsage(chain, options.KeyUsages) ? chain : null;
    }

    /// <summary>
    /// Maps chain to the supplied certificates up to the trust anchor.
    /// </summary>
    /// <returns>
    /// <c>null</c> if chain doesn't contain the anchor or has certificates which were not supplied, e.g. ones from the
    /// operating system store.
    /// </returns>
    private static List<X509Certificate2>? BuildVerifiedChain(X509Chain validator, X509Certificate2Collection certs)
    {
        var result = new List<X509Certificate2>();

        foreach (var element in validator.ChainElements)
        {
            var index = 0;

            while (index < certs.Count && !certs[index].RawDataMemory.Span.SequenceEqual(element.Certificate.RawDataMemory.Span))
                index++;

            if (index == certs.Count)
                return null;

            result.Add(certs[index]);

            if (index == 0)
                return result;
        }

        return null;
    }

    private static bool HasNameConstraints(X509Certificate2 cert) => cert.Extensions.Any(p => p.Oid?.Value == "2.5.29.30");

    // Same algorithms Go accepts for certificates. Notably MD5 and SHA-1 are not allowed.
    private static bool HasSecureSignatureAlgorithm(X509Certificate2 cert)
    {
        const string rsaPss = "1.2.840.113549.1.1.10";

        return cert.SignatureAlgorithm.Value switch
        {
            // RSA PKCS#1 v1.5 with SHA-256, SHA-384 and SHA-512.
            "1.2.840.113549.1.1.11" or "1.2.840.113549.1.1.12" or "1.2.840.113549.1.1.13" => true,

            // ECDSA with SHA-256, SHA-384 and SHA-512.
            "1.2.840.10045.4.3.2" or "1.2.840.10045.4.3.3" or "1.2.840.10045.4.3.4" => true,

            // Ed25519.
            "1.3.101.112" => true,

            // Hash algorithm is a parameter.
            rsaPss => GetRsaPssHashAlgorithm(cert)
                is "2.16.840.1.101.3.4.2.1" or "2.16.840.1.101.3.4.2.2" or "2.16.840.1.101.3.4.2.3",

            _ => false,
        };
    }

    private static string? GetRsaPssHashAlgorithm(X509Certificate2 cert)
    {
        var certificate = new AsnReader(cert.RawDataMemory, AsnEncodingRules.DER).ReadSequence();

        // TBSCertificate.
        certificate.ReadEncodedValue();

        var algorithm = certificate.ReadSequence();
        algorithm.ReadObjectIdentifier();

        var parameters = algorithm.ReadSequence();
        var hashTag = new Asn1Tag(TagClass.ContextSpecific, 0, true);

        // Hash is optional and defaults to SHA-1.
        if (!parameters.HasData || !parameters.PeekTag().HasSameClassAndValue(hashTag))
            return null;

        return parameters.ReadSequence(hashTag).ReadSequence().ReadObjectIdentifier();
    }

    /// <summary>
    /// Checks that at least one of the requested usages is allowed by every certificate in the chain.
    /// </summary>
    private static bool AllowsAnyKeyUsage(List<X509Certificate2> chain, IReadOnlyCollection<string> keyUsages)
    {
        if (keyUsages.Contains(X509VerifyOptions.AnyKeyUsage))
            return true;

        var remaining = new HashSet<string>(keyUsages);

        foreach (var cert in chain)
        {
            var allowed = cert.Extensions
                .OfType<X509EnhancedKeyUsageExtension>()
                .SelectMany(p => p.EnhancedKeyUsages.Cast<Oid>())
                .Select(p => p.Value)
                .ToHashSet();

            // Certificate without extended key usages is good for any of them.
            if (allowed.Count > 0 && !allowed.Contains(X509VerifyOptions.AnyKeyUsage))
                remaining.RemoveWhere(p => !allowed.Contains(p));
        }

        return remaining.Count > 0;
    }

    // Despite the name OPA supports other types of keys as well.
    private static object? X509ParseRsaPrivateKey(string pem)
    {
        if (string.IsNullOrEmpty(pem))
            throw new OpaBuiltinException("input PEM data was empty");

        var key = IsRawPem(pem) ? pem : Encoding.UTF8.GetString(Convert.FromBase64String(pem));

        // OPA uses only the first key but all of them have to be valid.
        return ParsePrivateKeys(key).FirstOrDefault()?.ToJwk();
    }

    private static X509CsrJson X509ParseCertificateRequest(string csr)
    {
        const string label = "CERTIFICATE REQUEST";

        var pem = IsRawPem(csr) ? csr : null;
        byte[]? der = null;

        if (pem == null)
        {
            der = Convert.FromBase64String(csr);

            if (IsRawPem(der))
                pem = Encoding.UTF8.GetString(der);
        }

        if (pem != null)
        {
            if (!PemEncoding.TryFind(pem, out var fields) || pem.AsSpan()[fields.Label] is not label)
                throw new FormatException("Invalid PEM-encoded certificate signing request");

            der = Convert.FromBase64String(pem[fields.Base64Data]);
        }

        return X509CsrJson.Parse(der);
    }

    private static object X509ParseKeypair(string cert, string key)
    {
        var certPem = DecodePemOrDer(cert, p => PemEncoding.WriteString("CERTIFICATE", p));
        var keyPem = DecodePemOrDer(key, GoPrivateKey.DerToPem);

        var privateKey = GoPrivateKey.ParsePem(keyPem).FirstOrDefault()
            ?? throw new CryptographicException("Failed to find private key");

        // Fails if key doesn't match the certificate.
        using var result = X509Certificate2.CreateFromPem(certPem, privateKey.Pem);

        return new
        {
            Certificate = ReadCertificateChain(certPem),
            PrivateKey = privateKey.ToJson(),
            Leaf = X509CertJson.ToJson(result),

            // OPA never sets these.
            SupportedSignatureAlgorithms = (object?)null,
            OCSPStaple = (object?)null,
            SignedCertificateTimestamps = (object?)null,
        };
    }

    // Like in OPA, only the first certificate is validated.
    private static List<string> ReadCertificateChain(string pem)
    {
        var result = new List<string>();
        var remaining = pem.AsSpan();

        while (PemEncoding.TryFind(remaining, out var fields))
        {
            if (remaining[fields.Label] is "CERTIFICATE")
                result.Add(Convert.ToBase64String(Convert.FromBase64String(remaining[fields.Base64Data].ToString())));

            remaining = remaining[fields.Location.End..];
        }

        return result;
    }

    private static object[]? CryptoParsePrivateKeys(string keys)
    {
        if (string.IsNullOrEmpty(keys))
            return null;

        return ParsePrivateKeys(keys).Select(p => p.ToJson()).ToArray();
    }

    private static GoPrivateKey[] ParsePrivateKeys(string keys)
    {
        string pem;

        try
        {
            pem = Encoding.UTF8.GetString(Convert.FromBase64String(keys));
        }
        catch (FormatException)
        {
            pem = keys;
        }

        return GoPrivateKey.ParsePem(pem).ToArray();
    }

    private static bool IsRawPem(ReadOnlySpan<char> pem) => pem.StartsWith("-----BEGIN");

    private static bool IsRawPem(ReadOnlySpan<byte> pem) => pem.StartsWith("-----BEGIN"u8);

    /// <summary>
    /// Converts PEM, base64 encoded PEM or base64 encoded DER to PEM.
    /// </summary>
    private static string DecodePemOrDer(string value, Func<byte[], string> derToPem)
    {
        if (IsRawPem(value))
            return value;

        var decoded = Convert.FromBase64String(value);
        return IsRawPem(decoded) ? Encoding.UTF8.GetString(decoded) : derToPem(decoded);
    }
}