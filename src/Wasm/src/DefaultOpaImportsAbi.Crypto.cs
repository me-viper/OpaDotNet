using System.Buffers;
using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;

using Microsoft.IdentityModel.Tokens;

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
            var chain = X509Verify(parsed, getOptions());

            if (chain != null)
                return [true, chain.Select(X509CertJson.ToJson).ToArray()];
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

    private static X509CertJson[]? X509ParseCertificates(string certs)
    {
        if (string.IsNullOrEmpty(certs))
            return null;

        var result = X509ParseInternal(certs);
        return result.Select(X509CertJson.ToJson).ToArray();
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

    private static JsonWebKey X509ParseRsaPrivateKey(string pem)
    {
        ReadOnlySpan<char> key;

        if (IsRawPem(pem))
            key = pem;
        else
        {
            var decodedPem = Convert.FromBase64String(pem);
            key = Encoding.UTF8.GetString(decodedPem);
        }

        using var rsa = RSA.Create();
        rsa.ImportFromPem(key);
        var k = new RsaSecurityKey(rsa);
        var result = JsonWebKeyConverter.ConvertFromRSASecurityKey(k);

        result.D = Base64UrlEncoder.Encode(GetRsaPrivateExponent(key));
        result.DP = TrimLeadingZeros(result.DP);
        result.DQ = TrimLeadingZeros(result.DQ);
        result.QI = TrimLeadingZeros(result.QI);

        return result;

        // Dotnet pads numbers to the size of the modulus.
        static string TrimLeadingZeros(string value)
            => Base64UrlEncoder.Encode(Base64UrlEncoder.DecodeBytes(value).AsSpan().TrimStart((byte)0).ToArray());
    }

    // On Windows RSA.ExportParameters recalculates private exponent. The result is equivalent but differs from the one in
    // the key, so it has to be read from the key itself.
    private static byte[] GetRsaPrivateExponent(ReadOnlySpan<char> pem)
    {
        while (PemEncoding.TryFind(pem, out var fields))
        {
            var label = pem[fields.Label];

            if (label is "RSA PRIVATE KEY" or "PRIVATE KEY")
            {
                var der = Convert.FromBase64String(pem[fields.Base64Data].ToString());
                var key = new AsnReader(der, AsnEncodingRules.BER).ReadSequence();

                // Version.
                key.ReadInteger();

                if (label is "PRIVATE KEY")
                {
                    // Algorithm.
                    key.ReadSequence();
                    key = new AsnReader(key.ReadOctetString(), AsnEncodingRules.BER).ReadSequence();
                    key.ReadInteger();
                }

                // Modulus and public exponent.
                key.ReadInteger();
                key.ReadInteger();

                return key.ReadIntegerBytes().Span.TrimStart((byte)0).ToArray();
            }

            pem = pem[fields.Location.End..];
        }

        throw new CryptographicException("Unable to find private key");
    }

    private static object X509ParseCertificateRequest(ReadOnlySpan<char> csr)
    {
        var csrBuf = ArrayPool<char>.Shared.Rent(csr.Length);

        try
        {
            DecodePemOrDer("CERTIFICATE REQUEST", csr, csrBuf, out var cw);

            var result = CertificateRequest.LoadSigningRequestPem(
                csrBuf.AsSpan(0, cw),
                HashAlgorithmName.MD5,
                CertificateRequestLoadOptions.SkipSignatureValidation | CertificateRequestLoadOptions.UnsafeLoadCertificateExtensions
                );

            // I've got no idea how to map this to expected https://pkg.go.dev/crypto/x509#CertificateRequest.
            // Further investigation required.
            return new
            {
                Subject = X500DnJson.ToJson(result.SubjectName),
                RawSubject = Convert.ToBase64String(result.SubjectName.RawData),
            };
        }
        finally
        {
            ArrayPool<char>.Shared.Return(csrBuf);
        }
    }

    private static object X509ParseKeypair(ReadOnlySpan<char> cert, ReadOnlySpan<char> pem)
    {
        ReadOnlySpan<char> decodedCert;
        ReadOnlySpan<char> decodedPem;

        char[]? certBuf = null;
        char[]? pemBuf = null;

        if (IsRawPem(cert))
            decodedCert = cert;
        else
        {
            certBuf = ArrayPool<char>.Shared.Rent(cert.Length);
            DecodePemOrDer("CERTIFICATE", cert, certBuf, out var cw);
            decodedCert = certBuf.AsSpan(0, cw);
        }

        if (IsRawPem(pem))
            decodedPem = pem;
        else
        {
            pemBuf = ArrayPool<char>.Shared.Rent(pem.Length);
            DecodePemOrDer("PRIVATE KEY", pem, pemBuf, out var cw);
            decodedPem = pemBuf.AsSpan(0, cw);
        }

        try
        {
            using var result = X509Certificate2.CreateFromPem(decodedCert, decodedPem);
            var keys = CryptoParsePrivateKeys(decodedPem);
            var certJson = X509CertJson.ToJson(result);

            return new
            {
                Certificate = new[] { certJson.Raw },
                PrivateKey = keys?.Length > 0 ? keys[0] : null,
            };
        }
        finally
        {
            if (certBuf != null)
                ArrayPool<char>.Shared.Return(certBuf);

            if (pemBuf != null)
                ArrayPool<char>.Shared.Return(pemBuf);
        }
    }

    private static object[]? CryptoParsePrivateKeys(ReadOnlySpan<char> keys)
    {
        if (keys.IsEmpty)
            return null;

        char[]? buf = null;

        try
        {
            ReadOnlySpan<char> decodedKeys;

            if (IsRawPem(keys))
                decodedKeys = keys;
            else
            {
                buf = ArrayPool<char>.Shared.Rent(keys.Length);

                DecodePem(keys, buf, out var charsWritten);
                decodedKeys = buf.AsSpan(0, charsWritten);
            }

            var iterations = 0;
            var result = new List<object>();

            while (PemEncoding.TryFind(decodedKeys, out var pem))
            {
                if (iterations++ > 1000)
                    throw new InvalidOperationException("Too many iterations");

                if (TryParsePrivateKey(decodedKeys[pem.Label], decodedKeys[pem.Location], out var k))
                    result.Add(k);

                decodedKeys = decodedKeys[pem.Location.End..];
            }

            return result.ToArray();
        }
        finally
        {
            if (buf != null)
                ArrayPool<char>.Shared.Return(buf);
        }
    }

    private static bool IsRawPem(ReadOnlySpan<char> pem) => pem.StartsWith("-----BEGIN");
    private static bool IsRawPem(ReadOnlySpan<byte> pem) => pem.StartsWith("-----BEGIN"u8);

    private static void DecodePemOrDer(
        ReadOnlySpan<char> type,
        ReadOnlySpan<char> keys,
        Span<char> result,
        out int charsWritten)
    {
        var bytes = ArrayPool<byte>.Shared.Rent(keys.Length);

        try
        {
            if (!Convert.TryFromBase64Chars(keys, bytes, out var bw))
            {
                keys.CopyTo(result);
                charsWritten = keys.Length;
                return;
            }

            if (!IsRawPem(bytes))
            {
                var pem = PemEncoding.Write(type, bytes.AsSpan(0, bw));
                pem.CopyTo(result);
                charsWritten = pem.Length;
                return;
            }

            charsWritten = Encoding.UTF8.GetChars(bytes.AsSpan(0, bw), result);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bytes);
        }
    }

    private static void DecodePem(ReadOnlySpan<char> keys, Span<char> result, out int charsWritten)
    {
        var bytes = ArrayPool<byte>.Shared.Rent(keys.Length);

        try
        {
            if (!Convert.TryFromBase64Chars(keys, bytes, out var bw))
            {
                keys.CopyTo(result);
                charsWritten = keys.Length;
                return;
            }

            charsWritten = Encoding.UTF8.GetChars(bytes.AsSpan(0, bw), result);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bytes);
        }
    }

    private static bool TryParsePrivateKey(
        ReadOnlySpan<char> label,
        ReadOnlySpan<char> key,
        [MaybeNullWhen(false)] out object result)
    {
        result = null;

        // PEM Label              | Import method on RSA
        // -------------------------------------------------------
        // RSA PRIVATE KEY        | RSA.ImportRSAPrivateKey
        // PRIVATE KEY            | RSA.ImportPkcs8PrivateKey
        // ENCRYPTED PRIVATE KEY  | RSA.ImportEncryptedPkcs8PrivateKey
        // RSA PUBLIC KEY         | RSA.ImportRSAPublicKey
        // PUBLIC KEY             | RSA.ImportSubjectPublicKeyInfo
        // EC PRIVATE KEY         | ECDsa.ImportSubjectPublicKeyInfo

        try
        {
            if (label is "EC PRIVATE KEY")
            {
                using var ecsa = ECDsa.Create();
                ecsa.ImportFromPem(key);
                var k = ecsa.ExportParameters(true);

                result = new { D = k.D.ToJson(), X = k.Q.X.ToJson(), Y = k.Q.Y.ToJson(), k.Curve };

                return true;
            }

            if (label is "RSA PRIVATE KEY" or "PRIVATE KEY")
            {
                using var rsa = RSA.Create();
                rsa.ImportFromPem(key);
                var k = rsa.ExportParameters(true);

                result = new
                {
                    D = GetRsaPrivateExponent(key).ToJson(),
                    E = k.Exponent.ToJson(),
                    N = k.Modulus.ToJson(),
                    Primes = new[] { k.P.ToJson(), k.Q.ToJson() },
                    Precomputed = new
                    {
                        Dp = k.DP.ToJson(),
                        Dq = k.DQ.ToJson(),
                        Qinv = k.InverseQ.ToJson(),
                    },
                };

                return true;
            }
        }
        catch (Exception)
        {
            // ignored
        }

        return false;
    }
}