using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace OpaDotNet.Wasm.Validation;

/// <summary>
/// Verifies signatures of bundle tokens.
/// </summary>
/// <remarks>
/// Microsoft.IdentityModel limits size of the token and requires long HMAC secrets. OPA does neither, so bundles which are
/// valid for OPA would be rejected.
/// </remarks>
internal static class JwsVerifier
{
    // Go refuses to use shorter keys.
    private const int MinRsaKeySize = 1024;

    /// <summary>
    /// Checks the signature.
    /// </summary>
    /// <param name="algorithm">Expected algorithm. Must never be taken from the token.</param>
    /// <param name="key">HMAC secret or PEM.</param>
    /// <param name="data">Signed data.</param>
    /// <param name="signature">Signature.</param>
    public static bool Verify(string algorithm, string key, byte[] data, byte[] signature)
    {
        return algorithm switch
        {
            "HS256" => CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), data), signature),
            "HS384" => CryptographicOperations.FixedTimeEquals(HMACSHA384.HashData(Encoding.UTF8.GetBytes(key), data), signature),
            "HS512" => CryptographicOperations.FixedTimeEquals(HMACSHA512.HashData(Encoding.UTF8.GetBytes(key), data), signature),
            "RS256" => VerifyRsa(key, data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1),
            "RS384" => VerifyRsa(key, data, signature, HashAlgorithmName.SHA384, RSASignaturePadding.Pkcs1),
            "RS512" => VerifyRsa(key, data, signature, HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1),
            "PS256" => VerifyRsa(key, data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss),
            "PS384" => VerifyRsa(key, data, signature, HashAlgorithmName.SHA384, RSASignaturePadding.Pss),
            "PS512" => VerifyRsa(key, data, signature, HashAlgorithmName.SHA512, RSASignaturePadding.Pss),
            "ES256" => VerifyEcdsa(key, data, signature, HashAlgorithmName.SHA256, 256),
            "ES384" => VerifyEcdsa(key, data, signature, HashAlgorithmName.SHA384, 384),
            "ES512" => VerifyEcdsa(key, data, signature, HashAlgorithmName.SHA512, 521),
            _ => throw new BundleSignatureValidationException($"Unsupported signing algorithm {algorithm}"),
        };
    }

    private static bool VerifyRsa(string key, byte[] data, byte[] signature, HashAlgorithmName hash, RSASignaturePadding padding)
    {
        using var rsa = ReadKey(key, p => p.GetRSAPublicKey(), RSA.Create);

        if (rsa.KeySize < MinRsaKeySize)
            throw new BundleSignatureValidationException($"RSA verification key must be at least {MinRsaKeySize} bits long");

        return rsa.VerifyData(data, signature, hash, padding);
    }

    private static bool VerifyEcdsa(string key, byte[] data, byte[] signature, HashAlgorithmName hash, int keySize)
    {
        using var ecdsa = ReadKey(key, p => p.GetECDsaPublicKey(), ECDsa.Create);

        if (ecdsa.KeySize != keySize)
        {
            throw new BundleSignatureValidationException(
                $"Verification key must use {keySize} bit curve but it uses {ecdsa.KeySize} bit one"
                );
        }

        return ecdsa.VerifyData(data, signature, hash);
    }

    private static T ReadKey<T>(string key, Func<X509Certificate2, T?> fromCertificate, Func<T> create)
        where T : AsymmetricAlgorithm
    {
        if (!PemEncoding.TryFind(key, out var fields))
            throw new BundleSignatureValidationException("Verification key is not a valid PEM");

        // Like OPA, use the first PEM block and ignore the rest.
        var pem = key.AsSpan()[fields.Location];

        if (key.AsSpan()[fields.Label] is "CERTIFICATE")
        {
            using var cert = X509Certificate2.CreateFromPem(pem);

            return fromCertificate(cert)
                ?? throw new BundleSignatureValidationException("Verification key type doesn't match the signing algorithm");
        }

        var result = create();

        try
        {
            result.ImportFromPem(pem);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }
}