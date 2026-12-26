using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Text;

using Microsoft.IdentityModel.Tokens;

namespace OpaDotNet.Wasm.GoCompat;

/// <summary>
/// Private key read from PEM the way OPA does.
/// </summary>
internal abstract record GoPrivateKey
{
    private const string RsaLabel = "RSA PRIVATE KEY";
    private const string EcLabel = "EC PRIVATE KEY";
    private const string Pkcs8Label = "PRIVATE KEY";

    /// <summary>
    /// PEM block the key was read from.
    /// </summary>
    public required string Pem { get; init; }

    /// <summary>
    /// Converts key to an object similar to what Go structures are serialized to.
    /// </summary>
    public abstract object ToJson();

    public abstract object ToJwk();

    /// <summary>
    /// Reads private keys skipping all other PEM blocks.
    /// </summary>
    /// <exception cref="CryptographicException">Key is malformed.</exception>
    /// <exception cref="OpaBuiltinException">Key is not supported.</exception>
    public static IEnumerable<GoPrivateKey> ParsePem(string pem)
    {
        var position = 0;

        while (PemEncoding.TryFind(pem.AsSpan(position), out var fields))
        {
            var block = pem.Substring(position + fields.Location.Start.Value, fields.Location.End.Value - fields.Location.Start.Value);
            var label = pem[(position + fields.Label.Start.Value)..(position + fields.Label.End.Value)];
            var data = pem[(position + fields.Base64Data.Start.Value)..(position + fields.Base64Data.End.Value)];

            position += fields.Location.End.Value;

            if (label is RsaLabel or EcLabel or Pkcs8Label)
                yield return Parse(label, Convert.FromBase64String(data), block);
        }
    }

    /// <summary>
    /// Converts key to PEM choosing the label by key contents.
    /// </summary>
    public static string DerToPem(byte[] der)
    {
        try
        {
            var key = new AsnReader(der, AsnEncodingRules.BER).ReadSequence();
            key.ReadInteger();
            var tag = key.PeekTag();

            var label = Pkcs8Label;

            if (tag.HasSameClassAndValue(Asn1Tag.Integer))
                label = RsaLabel;
            else if (tag.HasSameClassAndValue(Asn1Tag.PrimitiveOctetString))
                label = EcLabel;

            return PemEncoding.WriteString(label, der);
        }
        catch (AsnContentException ex)
        {
            throw new CryptographicException("Malformed private key", ex);
        }
    }

    private static GoPrivateKey Parse(string label, byte[] der, string pem)
    {
        try
        {
            return label switch
            {
                RsaLabel => ParseRsa(der, pem),
                EcLabel => ParseEc(der, false, pem),
                _ => ParsePkcs8(der, pem),
            };
        }
        catch (AsnContentException ex)
        {
            throw new CryptographicException("Malformed private key", ex);
        }
    }

    private static GoPrivateKey ParsePkcs8(byte[] der, string pem)
    {
        var key = new AsnReader(der, AsnEncodingRules.BER).ReadSequence();

        // Version.
        key.ReadInteger();

        var algorithm = key.ReadSequence().ReadObjectIdentifier();

        return algorithm switch
        {
            "1.2.840.113549.1.1.1" => ParseRsa(key.ReadOctetString(), pem),
            "1.2.840.10045.2.1" => ParseEc(der, true, pem),
            "1.3.101.112" => throw new OpaBuiltinException("Ed25519 keys are not supported"),
            "1.3.101.110" => throw new OpaBuiltinException("X25519 keys are not supported"),
            _ => throw new OpaBuiltinException($"Private key algorithm '{algorithm}' is not supported"),
        };
    }

    private static GoRsaPrivateKey ParseRsa(byte[] der, string pem)
    {
        using var rsa = RSA.Create();
        rsa.ImportRSAPrivateKey(der, out var read);
        EnsureNoTrailingData(der, read);

        var parameters = rsa.ExportParameters(true);

        // On Windows private exponent is recalculated on export. The result is equivalent but differs from the one in
        // the key, so it has to be read from the key itself.
        var key = new AsnReader(der, AsnEncodingRules.BER).ReadSequence();

        // Version, modulus and public exponent.
        key.ReadInteger();
        key.ReadInteger();
        key.ReadInteger();

        parameters.D = TrimLeadingZeros(key.ReadIntegerBytes().Span);

        return new(parameters) { Pem = pem };
    }

    private static GoEcPrivateKey ParseEc(byte[] der, bool isPkcs8, string pem)
    {
        using var ec = ECDsa.Create();
        int read;

        if (isPkcs8)
            ec.ImportPkcs8PrivateKey(der, out read);
        else
            ec.ImportECPrivateKey(der, out read);

        EnsureNoTrailingData(der, read);

        var parameters = ec.ExportParameters(true);

        var curve = parameters.Curve.IsNamed ? parameters.Curve.Oid.Value : null;

        var name = curve switch
        {
            "1.3.132.0.33" => "P-224",
            "1.2.840.10045.3.1.7" => "P-256",
            "1.3.132.0.34" => "P-384",
            "1.3.132.0.35" => "P-521",
            _ => throw new OpaBuiltinException($"Elliptic curve '{curve ?? parameters.Curve.Oid?.FriendlyName}' is not supported"),
        };

        return new(name, parameters) { Pem = pem };
    }

    private static void EnsureNoTrailingData(byte[] der, int read)
    {
        if (read != der.Length)
            throw new CryptographicException("Private key has trailing data");
    }

    protected static byte[] TrimLeadingZeros(ReadOnlySpan<byte> value) => value.TrimStart((byte)0).ToArray();

    // PrintMembers would otherwise expose the key.
    protected virtual bool PrintMembers(StringBuilder builder) => false;
}

internal sealed record GoRsaPrivateKey(RSAParameters Parameters) : GoPrivateKey
{
    public override object ToJson() => new
    {
        D = Parameters.D.ToJson(),
        E = Parameters.Exponent.ToJson(),
        N = Parameters.Modulus.ToJson(),
        Primes = new[] { Parameters.P.ToJson(), Parameters.Q.ToJson() },
        Precomputed = new
        {
            Dp = Parameters.DP.ToJson(),
            Dq = Parameters.DQ.ToJson(),
            Qinv = Parameters.InverseQ.ToJson(),

            // Used only for keys with more than two primes, which are not supported.
            CRTValues = Array.Empty<object>(),
        },
    };

    public override object ToJwk()
    {
        var result = JsonWebKeyConverter.ConvertFromRSASecurityKey(new RsaSecurityKey(Parameters));

        // Dotnet pads numbers to the size of the modulus.
        result.DP = Base64UrlEncoder.Encode(TrimLeadingZeros(Parameters.DP));
        result.DQ = Base64UrlEncoder.Encode(TrimLeadingZeros(Parameters.DQ));
        result.QI = Base64UrlEncoder.Encode(TrimLeadingZeros(Parameters.InverseQ));

        return result;
    }

    protected override bool PrintMembers(StringBuilder builder) => false;
}

internal sealed record GoEcPrivateKey(string CurveName, ECParameters Parameters) : GoPrivateKey
{
    public override object ToJson() => new
    {
        D = Parameters.D.ToJson(),
        X = Parameters.Q.X.ToJson(),
        Y = Parameters.Q.Y.ToJson(),
        Parameters.Curve,
    };

    // Unlike RSA numbers have to be padded to the size of the curve, which is how dotnet returns them.
    public override object ToJwk()
    {
        if (CurveName == "P-224")
            throw new OpaBuiltinException("Elliptic curve 'P-224' is not supported");

        return new
        {
            kty = "EC",
            crv = CurveName,
            d = Base64UrlEncoder.Encode(Parameters.D),
            x = Base64UrlEncoder.Encode(Parameters.Q.X),
            y = Base64UrlEncoder.Encode(Parameters.Q.Y),
        };
    }

    protected override bool PrintMembers(StringBuilder builder) => false;
}