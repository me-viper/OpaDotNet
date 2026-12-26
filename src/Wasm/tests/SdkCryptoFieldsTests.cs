using System.Formats.Asn1;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;

using Microsoft.IdentityModel.Tokens;

using OpaDotNet.Wasm.Tests.Common;

namespace OpaDotNet.Wasm.Tests;

public class SdkCryptoFieldsTests(ITestOutputHelper output) : SdkTestBase(output)
{
    private const string CommonName = "2.5.4.3";
    private const string SerialNumber = "2.5.4.5";
    private const string Country = "2.5.4.6";
    private const string Organization = "2.5.4.10";
    private const string OrganizationalUnit = "2.5.4.11";
    private const string Email = "1.2.840.113549.1.9.1";

    private static readonly DateTimeOffset NotBefore = new(2024, 1, 15, 10, 20, 30, TimeSpan.Zero);

    private static readonly DateTimeOffset NotAfter = new(2034, 7, 15, 11, 21, 31, TimeSpan.Zero);

    [Fact]
    public async Task SubjectNamesAsync()
    {
        var subject = Name(
            [(Country, "US")],
            [(Organization, "Org")],
            [(Organization, "Org")],
            [(OrganizationalUnit, "U1"), (OrganizationalUnit, "U2")],
            [("1.2.3.3.2.1", "custom")],
            [(SerialNumber, "42")],
            [(CommonName, "first")],
            [(CommonName, "*.last.test")],
            [(Email, "e@x.io")]
            );

        var expected = JsonNode.Parse(
            """
            [
                { "Type": [2, 5, 4, 6], "Value": "US" },
                { "Type": [2, 5, 4, 10], "Value": "Org" },
                { "Type": [2, 5, 4, 10], "Value": "Org" },
                { "Type": [2, 5, 4, 11], "Value": "U1" },
                { "Type": [2, 5, 4, 11], "Value": "U2" },
                { "Type": [1, 2, 3, 3, 2, 1], "Value": "custom" },
                { "Type": [2, 5, 4, 5], "Value": "42" },
                { "Type": [2, 5, 4, 3], "Value": "first" },
                { "Type": [2, 5, 4, 3], "Value": "*.last.test" },
                { "Type": [1, 2, 840, 113549, 1, 9, 1], "Value": "e@x.io" }
            ]
            """
            );

        var cert = await ParseCertificateAsync(subject);
        var csr = await ParseCertificateRequestAsync(subject);

        foreach (var name in new[] { cert["Subject"], cert["Issuer"], csr["Subject"] })
        {
            AssertJson(expected, name!["Names"]);
            AssertJson(new JsonArray("US"), name["Country"]);
            AssertJson(new JsonArray("Org", "Org"), name["Organization"]);
            AssertJson(new JsonArray("U1", "U2"), name["OrganizationalUnit"]);
            AssertJson("42", name["SerialNumber"]);
            AssertJson("*.last.test", name["CommonName"]);
            AssertJson(null, name["Locality"]);
        }
    }

    [Theory]
    [InlineData(UniversalTagNumber.UTF8String, "4F72C3A9", "Oré")]
    [InlineData(UniversalTagNumber.PrintableString, "2A2E6126", "*.a&")]
    [InlineData(UniversalTagNumber.T61String, "4F72E9", "Oré")]
    [InlineData(UniversalTagNumber.BMPString, "004F007200E9", "Oré")]
    [InlineData(UniversalTagNumber.BMPString, "004F00720000", "Or")]
    public async Task SubjectStringTypesAsync(UniversalTagNumber type, string content, string expected)
    {
        var bytes = Convert.FromHexString(content);
        var subject = RawName(p => p.WriteEncodedValue([(byte)type, (byte)bytes.Length, .. bytes]));

        var cert = await ParseCertificateAsync(subject);

        AssertJson(expected, cert["Subject"]!["CommonName"]);
    }

    [Fact]
    public async Task EmptySubjectAsync()
    {
        var cert = await ParseCertificateAsync(new X500DistinguishedName(string.Empty));

        AssertJson(string.Empty, cert["Subject"]!["CommonName"]);
        AssertJson(string.Empty, cert["Subject"]!["SerialNumber"]);
        AssertJson(null, cert["Subject"]!["Names"]);
    }

    [Fact]
    public async Task AlternativeNamesAsync()
    {
        var builder = new SubjectAlternativeNameBuilder();
        builder.AddDnsName("a.test");
        builder.AddDnsName("*.b.test");
        builder.AddDnsName("a.test");
        builder.AddEmailAddress("a@x.io");
        builder.AddEmailAddress("b@x.io");
        builder.AddUri(new Uri("spiffe://x/a"));
        builder.AddUri(new Uri("spiffe://x/b"));
        builder.AddUserPrincipalName("upn@x.io");

        var cert = await ParseCertificateAsync(Name([(CommonName, "cn.test")]), extensions: builder.Build());

        AssertJson(new JsonArray("a.test", "*.b.test", "a.test"), cert["DNSNames"]);
        AssertJson(new JsonArray("a@x.io", "b@x.io"), cert["EmailAddresses"]);
        AssertJson(new JsonArray("spiffe://x/a", "spiffe://x/b"), cert["URIStrings"]);
    }

    [Fact]
    public async Task UriSchemeAsync()
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);

        using (writer.PushSequence())
            writer.WriteCharacterString(UniversalTagNumber.IA5String, "HTTPS://Ex.test/A", new Asn1Tag(TagClass.ContextSpecific, 6));

        var cert = await ParseCertificateAsync(extensions: new X509Extension("2.5.29.17", writer.Encode(), false));

        AssertJson(new JsonArray("https://Ex.test/A"), cert["URIStrings"]);
    }

    [Fact]
    public async Task DoesNotTakeAlternativeNamesFromSubjectAsync()
    {
        var cert = await ParseCertificateAsync(Name([(CommonName, "cn.test")], [(Email, "e@x.io")]));

        AssertJson(null, cert["DNSNames"]);
        AssertJson(null, cert["EmailAddresses"]);
        AssertJson(null, cert["URIStrings"]);
    }

    [Theory]
    [InlineData("01", "1")]
    [InlineData("0A1B2C3D4E5F60718293", "47724914708969405121171")]
    [InlineData("00FF000000000000000000000000000000", "338953138925153547590470800371487866880")]
    public async Task SerialNumberAsync(string serial, string expected)
    {
        var cert = await ParseCertificateAsync(serial: Convert.FromHexString(serial));

        Assert.Equal(expected, cert["SerialNumber"]!.ToJsonString());
    }

    [Fact]
    public async Task ValidityIsUtcAsync()
    {
        var cert = await ParseCertificateAsync();

        AssertJson("2024-01-15T10:20:30Z", cert["NotBefore"]);
        AssertJson("2034-07-15T11:21:31Z", cert["NotAfter"]);
    }

    [Theory]
    [InlineData(true, 3, 3, false)]
    [InlineData(true, 0, 0, true)]
    [InlineData(true, null, -1, false)]
    [InlineData(false, null, -1, false)]
    public async Task MaxPathLenAsync(bool isCa, int? pathLength, int expected, bool expectedZero)
    {
        var constraints = new X509BasicConstraintsExtension(isCa, pathLength != null, pathLength ?? 0, true);
        var cert = await ParseCertificateAsync(extensions: constraints);

        AssertJson(isCa, cert["IsCA"]);
        AssertJson(expected, cert["MaxPathLen"]);
        AssertJson(expectedZero, cert["MaxPathLenZero"]);
    }

    [Fact]
    public async Task NoExtensionsAsync()
    {
        var cert = await ParseCertificateAsync();

        AssertJson(null, cert["Extensions"]);
        AssertJson(0, cert["MaxPathLen"]);
        AssertJson(false, cert["MaxPathLenZero"]);
    }

    [Fact]
    public async Task ExtensionsAsync()
    {
        var cert = await ParseCertificateAsync(
            extensions:
            [
                new X509Extension("1.3.6.1.4.1.311.99.1.1", [5, 0], false),
                new X509Extension("1.3.6.1.4.1.311.99.1", [5, 0], false),
            ]
            );

        var expected = JsonNode.Parse(
            """
            [
                { "Critical": false, "Id": [1, 3, 6, 1, 4, 1, 311, 99, 1, 1], "Value": "BQA=" },
                { "Critical": false, "Id": [1, 3, 6, 1, 4, 1, 311, 99, 1], "Value": "BQA=" }
            ]
            """
            );

        AssertJson(expected, cert["Extensions"]);
    }

    [Fact]
    public async Task EcPrivateKeyAsync()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var expected = key.ExportParameters(true);

        var actual = (await EvaluateAsync($"crypto.parse_private_keys(`{key.ExportECPrivateKeyPem()}`)"))[0]!;

        AssertNumber(expected.D, actual["D"]);
        AssertNumber(expected.Q.X, actual["X"]);
        AssertNumber(expected.Q.Y, actual["Y"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RsaPrivateKeyAsync(bool isPkcs8)
    {
        using var rsa = RSA.Create(2048);
        var expected = rsa.ExportParameters(true);
        var pem = MakeRsaKey(expected, isPkcs8, out var exponent);

        var actual = (await EvaluateAsync($"crypto.parse_private_keys(`{pem}`)"))[0]!;

        AssertNumber(exponent, actual["D"]);
        AssertNumber(expected.Exponent, actual["E"]);
        AssertNumber(expected.Modulus, actual["N"]);
        AssertNumber(expected.P, actual["Primes"]![0]);
        AssertNumber(expected.Q, actual["Primes"]![1]);
        AssertNumber(expected.DP, actual["Precomputed"]!["Dp"]);
        AssertNumber(expected.DQ, actual["Precomputed"]!["Dq"]);
        AssertNumber(expected.InverseQ, actual["Precomputed"]!["Qinv"]);

        var jwk = await EvaluateAsync($"crypto.x509.parse_rsa_private_key(`{pem}`)");

        AssertJson(Base64UrlEncoder.Encode(exponent), jwk["d"]);
        AssertJson(Base64UrlEncoder.Encode(expected.Modulus), jwk["n"]);
        AssertJson(Base64UrlEncoder.Encode(expected.DP.AsSpan().TrimStart((byte)0).ToArray()), jwk["dp"]);
        AssertJson(Base64UrlEncoder.Encode(expected.DQ.AsSpan().TrimStart((byte)0).ToArray()), jwk["dq"]);
        AssertJson(Base64UrlEncoder.Encode(expected.InverseQ.AsSpan().TrimStart((byte)0).ToArray()), jwk["qi"]);
    }

    // Private exponent can be calculated using either Euler's or Carmichael's function. Results are equivalent but only
    // one of them survives export from RSA, so test has to make sure it's neither changed nor replaced with another one.
    private static string MakeRsaKey(RSAParameters key, bool useSmallExponent, out byte[] exponent)
    {
        var p = new BigInteger(key.P, true, true) - 1;
        var q = new BigInteger(key.Q, true, true) - 1;
        var e = new BigInteger(key.Exponent, true, true);
        var modulus = useSmallExponent ? p * q / BigInteger.GreatestCommonDivisor(p, q) : p * q;

        // e^-1 mod modulus = (1 + k * modulus) / e
        var k = BigInteger.One;

        while (!((1 + k * modulus) % e).IsZero)
            k++;

        exponent = ((1 + k * modulus) / e).ToByteArray(true, true);

        var writer = new AsnWriter(AsnEncodingRules.DER);

        using (writer.PushSequence())
        {
            writer.WriteInteger(0);

            foreach (var number in new[] { key.Modulus, key.Exponent, exponent, key.P, key.Q, key.DP, key.DQ, key.InverseQ })
                writer.WriteInteger(new BigInteger(number, true, true));
        }

        if (!useSmallExponent)
            return PemEncoding.WriteString("RSA PRIVATE KEY", writer.Encode());

        var pkcs8 = new AsnWriter(AsnEncodingRules.DER);

        using (pkcs8.PushSequence())
        {
            pkcs8.WriteInteger(0);

            using (pkcs8.PushSequence())
            {
                pkcs8.WriteObjectIdentifier("1.2.840.113549.1.1.1");
                pkcs8.WriteNull();
            }

            pkcs8.WriteOctetString(writer.Encode());
        }

        return PemEncoding.WriteString("PRIVATE KEY", pkcs8.Encode());
    }

    private static X500DistinguishedName Name(params (string Type, string Value)[][] names)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);

        using (writer.PushSequence())
        {
            foreach (var rdn in names)
            {
                using (writer.PushSetOf())
                {
                    foreach (var (type, value) in rdn)
                    {
                        using (writer.PushSequence())
                        {
                            writer.WriteObjectIdentifier(type);
                            writer.WriteCharacterString(UniversalTagNumber.UTF8String, value);
                        }
                    }
                }
            }
        }

        return new(writer.Encode());
    }

    private static X500DistinguishedName RawName(Action<AsnWriter> writeValue)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);

        using (writer.PushSequence())
            using (writer.PushSetOf())
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(CommonName);
                    writeValue(writer);
                }

        return new(writer.Encode());
    }

    private static CertificateRequest MakeRequest(X500DistinguishedName? subject, ECDsa key)
        => new(subject ?? Name([(CommonName, "test")]), key, HashAlgorithmName.SHA256);

    private async Task<JsonNode> ParseCertificateAsync(
        X500DistinguishedName? subject = null,
        byte[]? serial = null,
        params X509Extension[] extensions)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = MakeRequest(subject, key);

        foreach (var extension in extensions)
            request.CertificateExtensions.Add(extension);

        using var cert = request.Create(
            request.SubjectName,
            X509SignatureGenerator.CreateForECDsa(key),
            NotBefore,
            NotAfter,
            serial ?? [1]
            );

        return (await EvaluateAsync($"crypto.x509.parse_certificates(`{cert.ExportCertificatePem()}`)"))[0]!;
    }

    private async Task<JsonNode> ParseCertificateRequestAsync(X500DistinguishedName subject)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pem = MakeRequest(subject, key).CreateSigningRequestPem();

        return await EvaluateAsync($"crypto.x509.parse_certificate_request(`{pem}`)");
    }

    private async Task<JsonNode> EvaluateAsync(string expression)
    {
        var result = await BuildAndEvaluate<JsonNode>($"result := {expression}", true);
        return result["result"]!;
    }

    private static void AssertJson(JsonNode? expected, JsonNode? actual)
        => Assert.True(JsonNode.DeepEquals(expected, actual), $"Expected: {expected?.ToJsonString()}\nActual: {actual?.ToJsonString()}");

    private static void AssertNumber(byte[]? expected, JsonNode? actual)
        => Assert.Equal(new BigInteger(expected, true, true).ToString(CultureInfo.InvariantCulture), actual!.ToJsonString());
}