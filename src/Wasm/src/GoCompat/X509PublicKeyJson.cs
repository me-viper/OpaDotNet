using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;

namespace OpaDotNet.Wasm.GoCompat;

/// <summary>
/// Public key of a certificate or a certificate request.
/// </summary>
/// <param name="Algorithm">https://pkg.go.dev/crypto/x509#PublicKeyAlgorithm.</param>
/// <param name="Key">Object similar to what Go keys are serialized to, <c>null</c> if algorithm is unknown.</param>
internal sealed record X509PublicKeyJson(int Algorithm, object? Key)
{
    // Keys are read without dotnet classes because set of algorithms they support depends on the platform.
    /// <exception cref="CryptographicException">Key is malformed.</exception>
    /// <exception cref="AsnContentException">Key is malformed.</exception>
    public static X509PublicKeyJson Read(ReadOnlyMemory<byte> publicKeyInfo)
    {
        var info = new AsnReader(publicKeyInfo, AsnEncodingRules.DER).ReadSequence();
        var algorithm = info.ReadSequence();
        var type = algorithm.ReadObjectIdentifier();
        var parameters = algorithm.HasData ? algorithm.ReadEncodedValue() : ReadOnlyMemory<byte>.Empty;
        var data = info.ReadBitString(out _);

        return type switch
        {
            "1.2.840.113549.1.1.1" => new(1, ReadRsa(parameters, data)),
            "1.2.840.10040.4.1" => new(2, ReadDsa(parameters, data)),
            "1.2.840.10045.2.1" => new(3, ReadEc(parameters, data)),
            "1.3.101.112" => new(4, Convert.ToBase64String(ReadRaw(parameters, data, 32))),

            // Go doesn't expose any fields of ML-DSA keys.
            "2.16.840.1.101.3.4.3.17" => new(5, ReadMlDsa(parameters, data, 1312)),
            "2.16.840.1.101.3.4.3.18" => new(5, ReadMlDsa(parameters, data, 1952)),
            "2.16.840.1.101.3.4.3.19" => new(5, ReadMlDsa(parameters, data, 2592)),
            _ => new(0, null),
        };
    }

    private static object ReadRsa(ReadOnlyMemory<byte> parameters, byte[] data)
    {
        if (!parameters.Span.SequenceEqual((ReadOnlySpan<byte>)[5, 0]))
            throw new CryptographicException("RSA key is missing NULL parameters");

        var key = new AsnReader(data, AsnEncodingRules.DER).ReadSequence();
        var modulus = ReadPositive(key);

        if (!key.TryReadInt64(out var exponent) || exponent <= 0)
            throw new CryptographicException("Invalid RSA public exponent");

        return new { N = modulus, E = exponent };
    }

    private static object ReadDsa(ReadOnlyMemory<byte> parameters, byte[] data)
    {
        var domain = new AsnReader(parameters, AsnEncodingRules.DER).ReadSequence();

        return new
        {
            P = ReadPositive(domain),
            Q = ReadPositive(domain),
            G = ReadPositive(domain),
            Y = ReadPositive(new AsnReader(data, AsnEncodingRules.DER)),
        };
    }

    private static object ReadEc(ReadOnlyMemory<byte> parameters, byte[] data)
    {
        var curve = new AsnReader(parameters, AsnEncodingRules.DER).ReadObjectIdentifier() switch
        {
            "1.3.132.0.33" => PrimeCurve.P224,
            "1.2.840.10045.3.1.7" => PrimeCurve.P256,
            "1.3.132.0.34" => PrimeCurve.P384,
            "1.3.132.0.35" => PrimeCurve.P521,
            _ => throw new CryptographicException("Unsupported elliptic curve"),
        };

        // Only uncompressed points are supported.
        if (data.Length != 1 + curve.Size * 2 || data[0] != 4)
            throw new CryptographicException("Invalid public key");

        var x = new BigInteger(data.AsSpan(1, curve.Size), true, true);
        var y = new BigInteger(data.AsSpan(1 + curve.Size), true, true);

        if (!curve.Contains(x, y))
            throw new CryptographicException("Public key point is not on the curve");

        // Go doesn't expose any fields of the curve.
        return new { Curve = new object(), X = new BigIntJson(x), Y = new BigIntJson(y) };
    }

    private static byte[] ReadRaw(ReadOnlyMemory<byte> parameters, byte[] data, int size)
    {
        if (!parameters.IsEmpty)
            throw new CryptographicException("Public key is encoded with illegal parameters");

        if (data.Length != size)
            throw new CryptographicException("Wrong public key size");

        return data;
    }

    private static object ReadMlDsa(ReadOnlyMemory<byte> parameters, byte[] data, int size)
    {
        ReadRaw(parameters, data, size);
        return new();
    }

    private static BigIntJson ReadPositive(AsnReader reader)
    {
        var result = reader.ReadInteger();

        if (result.Sign <= 0)
            throw new CryptographicException("Public key contains zero or negative parameter");

        return new(result);
    }

    /// <summary>
    /// Elliptic curve <c>y^2 = x^3 - 3x + b (mod p)</c>.
    /// </summary>
    private sealed record PrimeCurve(int Size, BigInteger P, BigInteger B)
    {
        public static readonly PrimeCurve P224 = new(
            28,
            Pow2(224) - Pow2(96) + 1,
            Parse("B4050A850C04B3ABF54132565044B0B7D7BFD8BA270B39432355FFB4")
            );

        public static readonly PrimeCurve P256 = new(
            32,
            Pow2(256) - Pow2(224) + Pow2(192) + Pow2(96) - 1,
            Parse("5AC635D8AA3A93E7B3EBBD55769886BC651D06B0CC53B0F63BCE3C3E27D2604B")
            );

        public static readonly PrimeCurve P384 = new(
            48,
            Pow2(384) - Pow2(128) - Pow2(96) + Pow2(32) - 1,
            Parse("B3312FA7E23EE7E4988E056BE3F82D19181D9C6EFE8141120314088F5013875AC656398D8A2ED19D2A85C8EDD3EC2AEF")
            );

        public static readonly PrimeCurve P521 = new(
            66,
            Pow2(521) - 1,
            Parse(
                "0051953EB9618E1C9A1F929A21A0B68540EEA2DA725B99B315F3B8B489918EF109E156193951EC7E937B1652C0BD3BB1BF07"
                + "3573DF883D2C34F1EF451FD46B503F00"
                )
            );

        public bool Contains(BigInteger x, BigInteger y)
            => x < P && y < P && ((x * x - 3) * x + B - y * y) % P == 0;

        private static BigInteger Pow2(int exponent) => BigInteger.One << exponent;

        private static BigInteger Parse(string hex) => new(Convert.FromHexString(hex), true, true);
    }
}