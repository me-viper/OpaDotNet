using System.Formats.Asn1;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;

using OpaDotNet.Wasm.Tests.Common;

namespace OpaDotNet.Wasm.Tests;

// Expected values were verified against OPA.
public class SdkCryptoExtensionsTests(ITestOutputHelper output) : SdkTestBase(output)
{
    private const string EcdsaSha256 = "300A06082A8648CE3D040302";
    private const string EcAlgorithm = "301306072A8648CE3D020106082A8648CE3D030107";
    private const string RsaAlgorithm = "300D06092A864886F70D0101010500";

    private const string EcX = "6B17D1F2E12C4247F8BCE6E563A440F277037D812DEB33A0F4A13945D898C296";
    private const string EcY = "4FE342E2FE1A7F9B8EE7EB4A7C0F9E162BCE33576B315ECECBB6406837BF51F5";

    private const string EcKeyJson = """
        {
            "Curve": {},
            "X": 48439561293906451759052585252797914202762949526041747995844080717082404635286,
            "Y": 36134250956749795798585127919587881956611106672985015071877198253568414405109
        }
        """;

    [Fact]
    public async Task ExtendedKeyUsagesAsync()
    {
        string[] oids =
        [
            "2.5.29.37.0", "1.3.6.1.5.5.7.3.1", "1.3.6.1.5.5.7.3.2", "1.3.6.1.5.5.7.3.3", "1.3.6.1.5.5.7.3.4",
            "1.3.6.1.5.5.7.3.5", "1.3.6.1.5.5.7.3.6", "1.3.6.1.5.5.7.3.7", "1.3.6.1.5.5.7.3.8", "1.3.6.1.5.5.7.3.9",
            "1.3.6.1.4.1.311.10.3.3", "2.16.840.1.113730.4.1", "1.3.6.1.4.1.311.2.1.22", "1.3.6.1.4.1.311.61.1.1",
            "1.2.3.4.5",
        ];

        var usages = new OidCollection();

        foreach (var oid in oids)
            usages.Add(new Oid(oid));

        var cert = await ParseCertificateAsync(new X509EnhancedKeyUsageExtension(usages, false));

        AssertJson("[0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13]", cert["ExtKeyUsage"]);
        AssertJson("[[1, 2, 3, 4, 5]]", cert["UnknownExtKeyUsage"]);
    }

    [Theory]
    [InlineData("0A000001", "10.0.0.1")]
    [InlineData("00000000000000000000000000000001", "::1")]
    [InlineData("00000000000000000000000000000000", "::")]
    [InlineData("20010DB8000000010000000000000001", "2001:db8:0:1::1")]
    [InlineData("20010DB8000000000001000000000001", "2001:db8::1:0:0:1")]
    [InlineData("20010DB8000100000001000200030004", "2001:db8:1:0:1:2:3:4")]

    // Dotnet uses IPv4 notation for these.
    [InlineData("00000000000000000000000001020304", "::102:304")]
    [InlineData("FE8000000000000000005EFE01020304", "fe80::5efe:102:304")]
    public async Task IpAddressesAsync(string address, string expected)
    {
        var cert = await ParseCertificateAsync(AlternativeName(7, Convert.FromHexString(address)));

        AssertJson($"""["{expected}"]""", cert["IPAddresses"]);
        AssertJson("null", cert["DNSNames"]);
    }

    [Theory]
    [InlineData(
        "HTTPS://u:p@Ex.test:8443/a%20b/%2Fc?q=1&z=%20#f",
        """{ "Scheme": "https", "User": {}, "Host": "Ex.test:8443", "Path": "/a b//c", "RawPath": "/a%20b/%2Fc", "RawQuery": "q=1&z=%20", "Fragment": "f" }"""
        )]
    [InlineData("spiffe://x/a", """{ "Scheme": "spiffe", "Host": "x", "Path": "/a" }""")]
    [InlineData("urn:a:b", """{ "Scheme": "urn", "Opaque": "a:b" }""")]
    [InlineData("http://[2001:db8::1%25en0]:80/", """{ "Scheme": "http", "Host": "[2001:db8::1%en0]:80", "Path": "/" }""")]
    [InlineData("http://h?", """{ "Scheme": "http", "Host": "h", "ForceQuery": true }""")]
    [InlineData("http://h/#a%2Fb", """{ "Scheme": "http", "Host": "h", "Path": "/", "Fragment": "a/b", "RawFragment": "a%2Fb" }""")]
    [InlineData("file:/a", """{ "Scheme": "file", "OmitHost": true, "Path": "/a" }""")]
    [InlineData("/a:b", """{ "Path": "/a:b" }""")]
    [InlineData("*", """{ "Path": "*" }""")]
    public async Task UrisAsync(string uri, string expectedFields)
    {
        var expected = JsonNode.Parse(
            """
            {
                "Scheme": "", "Opaque": "", "User": null, "Host": "", "Path": "", "RawPath": "", "OmitHost": false,
                "ForceQuery": false, "RawQuery": "", "Fragment": "", "RawFragment": ""
            }
            """
            )!;

        foreach (var (name, value) in JsonNode.Parse(expectedFields)!.AsObject())
            expected[name] = value?.DeepClone();

        var cert = await ParseCertificateAsync(AlternativeName(6, Encoding.ASCII.GetBytes(uri)));

        AssertJson($"[{expected.ToJsonString()}]", cert["URIs"]);
    }

    [Theory]
    [InlineData("http://a.test:8x/")]
    [InlineData("http://a:1:2/")]
    [InlineData("http://%41.test/")]
    [InlineData("http://a b/")]
    [InlineData("http://a..b/")]
    [InlineData("http://a.test./")]
    [InlineData("http://[1.2.3.4]/")]
    [InlineData("http://[::1/")]
    [InlineData("http://x[::1]/")]
    [InlineData("http://u<@h/")]
    [InlineData("http://u%zz@h/")]
    [InlineData("http://h/%zz")]
    [InlineData("http://h/#%zz")]
    [InlineData("http://h/\n")]
    [InlineData(":a")]
    [InlineData("1a:b")]
    public async Task MalformedUriAsync(string uri)
        => await AssertMalformedAsync(AlternativeName(6, Encoding.ASCII.GetBytes(uri)));

    [Fact]
    public async Task NameConstraintsAsync()
    {
        var permitted = Sequence(0xA0, Names((2, ".a.test"), (1, "u@x.io"), (1, "x.io"), (6, "h.test"), (7, "\n\0\0\0ÿ\0\0\0")));
        var excluded = Sequence(0xA1, Names((2, "b.test"), (6, ".bad.test"), (7, " \u0001\r¸" + new string('\0', 12) + "ÿÿÿÿ" + new string('\0', 12))));

        var cert = await ParseCertificateAsync(new X509Extension("2.5.29.30", Sequence(0x30, permitted, excluded), true));

        AssertJson("true", cert["PermittedDNSDomainsCritical"]);
        AssertJson("""[".a.test"]""", cert["PermittedDNSDomains"]);
        AssertJson("""["u@x.io", "x.io"]""", cert["PermittedEmailAddresses"]);
        AssertJson("""["h.test"]""", cert["PermittedURIDomains"]);
        AssertJson("""[{ "IP": "10.0.0.0", "Mask": "/wAAAA==" }]""", cert["PermittedIPRanges"]);
        AssertJson("""["b.test"]""", cert["ExcludedDNSDomains"]);
        AssertJson("null", cert["ExcludedEmailAddresses"]);
        AssertJson("""[".bad.test"]""", cert["ExcludedURIDomains"]);
        AssertJson("""[{ "IP": "2001:db8::", "Mask": "/////wAAAAAAAAAAAAAAAA==" }]""", cert["ExcludedIPRanges"]);
        AssertJson("null", cert["UnhandledCriticalExtensions"]);
    }

    [Theory]
    [InlineData(2, "a.test.")]
    [InlineData(2, "a..test")]
    [InlineData(2, "a test")]
    [InlineData(2, "é")]
    [InlineData(1, "@a")]
    [InlineData(1, "a..b@c")]
    [InlineData(1, "\"a@c")]
    [InlineData(1, "a@b@c")]
    [InlineData(6, "1.2.3.4")]
    [InlineData(6, "::1")]
    [InlineData(7, "\n\0\0\0")]
    [InlineData(7, "\n\0\0\0ÿ\0ÿ\0")]
    public async Task MalformedNameConstraintAsync(int type, string value)
        => await AssertMalformedAsync(
            new X509Extension("2.5.29.30", Sequence(0x30, Sequence(0xA0, Names((type, value)))), false)
            );

    [Theory]
    [InlineData("a@b.test")]
    [InlineData("\"a b\"@c")]
    [InlineData("\"a\\\"b\"@c")]
    [InlineData("a\\@b@c")]
    public async Task MailboxConstraintAsync(string mailbox)
    {
        var extension = new X509Extension("2.5.29.30", Sequence(0x30, Sequence(0xA0, Names((1, mailbox)))), false);
        var cert = await ParseCertificateAsync(extension);

        AssertJson(new JsonArray(mailbox).ToJsonString(), cert["PermittedEmailAddresses"]);
    }

    [Theory]
    [InlineData("3000", 0, false, 0, false)]
    [InlineData("3006800103810100", 3, false, 0, true)]
    [InlineData("3003800100", 0, true, 0, false)]
    [InlineData("3003810105", 0, false, 5, false)]
    public async Task PolicyConstraintsAsync(string value, int require, bool requireZero, int inhibit, bool inhibitZero)
    {
        var cert = await ParseCertificateAsync(Extension("2.5.29.36", value));

        AssertJson($"{require}", cert["RequireExplicitPolicy"]);
        AssertJson(requireZero ? "true" : "false", cert["RequireExplicitPolicyZero"]);
        AssertJson($"{inhibit}", cert["InhibitPolicyMapping"]);
        AssertJson(inhibitZero ? "true" : "false", cert["InhibitPolicyMappingZero"]);
    }

    [Theory]
    [InlineData("020100", 0, true)]
    [InlineData("020102", 2, false)]
    public async Task InhibitAnyPolicyAsync(string value, int expected, bool expectedZero)
    {
        var cert = await ParseCertificateAsync(Extension("2.5.29.54", value));

        AssertJson($"{expected}", cert["InhibitAnyPolicy"]);
        AssertJson(expectedZero ? "true" : "false", cert["InhibitAnyPolicyZero"]);
    }

    [Fact]
    public async Task PoliciesAsync()
    {
        var cert = await ParseCertificateAsync(

            // 1.2.3 and 1.2.4294967296, which doesn't fit into int32.
            Extension("2.5.29.32", "3010300406022A0330080606" + "2A9080808000"),

            // 1.2.3 is mapped to 1.2.4.
            Extension("2.5.29.33", "300A300806022A0306022A04")
            );

        AssertJson("""["1.2.3", "1.2.4294967296"]""", cert["Policies"]);
        AssertJson("[[1, 2, 3]]", cert["PolicyIdentifiers"]);
        AssertJson("""[{ "IssuerDomainPolicy": "1.2.3", "SubjectDomainPolicy": "1.2.4" }]""", cert["PolicyMappings"]);
    }

    [Fact]
    public async Task UrlsAsync()
    {
        var access = Sequence(
            0x30,
            Sequence(0x30, Convert.FromHexString("06082B06010505073001"), Name(6, "http://ocsp.test")),
            Sequence(0x30, Convert.FromHexString("06082B06010505073002"), Name(6, "http://ca.test/i.cer")),
            Sequence(0x30, Convert.FromHexString("06022A03"), Name(6, "http://unknown.test"))
            );

        var points = Sequence(
            0x30,
            Sequence(0x30, Sequence(0xA0, Sequence(0xA0, Name(6, "http://crl.test/a"), Name(6, "http://crl.test/b")))),
            Sequence(0x30, Sequence(0xA0, Sequence(0xA0, Name(6, "http://crl.test/c"))))
            );

        var cert = await ParseCertificateAsync(
            new X509Extension("1.3.6.1.5.5.7.1.1", access, false),
            new X509Extension("2.5.29.31", points, false)
            );

        AssertJson("""["http://ocsp.test"]""", cert["OCSPServer"]);
        AssertJson("""["http://ca.test/i.cer"]""", cert["IssuingCertificateURL"]);
        AssertJson("""["http://crl.test/a", "http://crl.test/b", "http://crl.test/c"]""", cert["CRLDistributionPoints"]);
    }

    [Fact]
    public async Task UnhandledCriticalExtensionsAsync()
    {
        var cert = await ParseCertificateAsync(
            new X509Extension("1.2.3.4", [5, 0], true),
            new X509Extension("1.2.3.5", [5, 0], false),
            new X509BasicConstraintsExtension(false, false, 0, true),

            // There are no supported names.
            new X509Extension("2.5.29.17", [0x30, 0], true)
            );

        AssertJson("[[1, 2, 3, 4], [2, 5, 29, 17]]", cert["UnhandledCriticalExtensions"]);
        AssertJson("true", cert["BasicConstraintsValid"]);
    }

    [Fact]
    public async Task NoExtensionsAsync()
    {
        var cert = await ParseCertificateAsync();

        string[] nulls =
        [
            "ExtKeyUsage", "UnknownExtKeyUsage", "IPAddresses", "URIs", "PermittedDNSDomains", "ExcludedDNSDomains",
            "PermittedIPRanges", "ExcludedIPRanges", "PermittedEmailAddresses", "ExcludedEmailAddresses",
            "PermittedURIDomains", "ExcludedURIDomains", "Policies", "PolicyIdentifiers", "PolicyMappings", "OCSPServer",
            "IssuingCertificateURL", "CRLDistributionPoints", "UnhandledCriticalExtensions", "ExtraExtensions",
        ];

        string[] zeros = ["InhibitAnyPolicy", "InhibitPolicyMapping", "RequireExplicitPolicy"];

        foreach (var name in nulls)
            AssertField("null", cert, name);

        foreach (var name in zeros)
        {
            AssertField("0", cert, name);
            AssertField("false", cert, $"{name}Zero");
        }

        AssertField("false", cert, "BasicConstraintsValid");
        AssertField("false", cert, "PermittedDNSDomainsCritical");
        AssertField("null", cert["Subject"]!, "PostalCode");
        AssertField("null", cert["Subject"]!, "ExtraNames");
    }

    [Theory]
    [InlineData("2.5.29.14", "0500")]
    [InlineData("2.5.29.15", "0500")]
    [InlineData("2.5.29.17", "0500")]
    [InlineData("2.5.29.17", "300787050102030405")]
    [InlineData("2.5.29.17", "3012871000000000000000000000FFFF01020304")]
    [InlineData("2.5.29.17", "30038201E9")]
    [InlineData("2.5.29.19", "30030201FF")]
    [InlineData("2.5.29.30", "3000")]
    [InlineData("2.5.29.31", "0500")]
    [InlineData("2.5.29.32", "300C300406022A03300406022A03")]
    [InlineData("2.5.29.33", "3006300406022A03")]
    [InlineData("2.5.29.35", "0500")]
    [InlineData("2.5.29.36", "300B8009010203040506070809")]
    [InlineData("2.5.29.37", "3003020101")]
    [InlineData("2.5.29.54", "0500")]
    [InlineData("1.3.6.1.5.5.7.1.1", "0500")]
    public async Task MalformedExtensionAsync(string oid, string value) => await AssertMalformedAsync(Extension(oid, value));

    [Theory]
    [InlineData("2.5.29.14", "0400")]
    [InlineData("2.5.29.35", "3000")]
    [InlineData("1.3.6.1.5.5.7.1.1", "3000")]
    public async Task IncorrectlyCriticalExtensionAsync(string oid, string value)
    {
        await AssertMalformedAsync(new X509Extension(oid, Convert.FromHexString(value), true));
        await ParseCertificateAsync(new X509Extension(oid, Convert.FromHexString(value), false));
    }

    [Fact]
    public async Task TrailingBackslashAsync()
    {
        var cert = await ParseCertificateAsync(AlternativeName(1, Encoding.ASCII.GetBytes("a\\")));

        AssertJson("""["a\\"]""", cert["EmailAddresses"]);
    }

    [Fact]
    public async Task DuplicateExtensionAsync()
        => await AssertMalformedAsync(Extension("1.2.3", "0500"), Extension("1.2.3", "0500"));

    [Fact]
    public async Task VerifyMalformedExtensionAsync()
    {
        using var rootKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var rootRequest = new CertificateRequest("CN=root", rootKey, HashAlgorithmName.SHA256);
        rootRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));

        using var root = rootRequest.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddDays(2));

        var leafRequest = new CertificateRequest("CN=leaf", rootKey, HashAlgorithmName.SHA256);
        using var leaf = leafRequest.Create(root, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1), [1]);

        var malformed = MakeCertificate(extensions: Extension("2.5.29.30", "3000"));

        var chain = $"{root.ExportCertificatePem()}\n{leaf.ExportCertificatePem()}";
        var malformedChain = $"{root.ExportCertificatePem()}\n{ToPem(malformed)}\n{leaf.ExportCertificatePem()}";

        var valid = await EvaluateAsync($"crypto.x509.parse_and_verify_certificates(`{chain}`)");
        AssertJson("true", valid![0]);
        AssertField("3", valid[1]![0]!, "PublicKeyAlgorithm");

        // Certificate is not a part of the chain but it still has to be valid.
        AssertJson("[false, []]", await EvaluateAsync($"crypto.x509.parse_and_verify_certificates(`{malformedChain}`)"));
    }

    public static TheoryData<string, string, int, string> PublicKeys => new()
    {
        { EcAlgorithm, $"04{EcX}{EcY}", 3, EcKeyJson },
        { RsaAlgorithm, "300A020300C1C10203010001", 1, """{ "N": 49601, "E": 65537 }""" },

        // P = 23, Q = 11, G = 4 and Y = 8.
        { "301406072A8648CE380401300902011702010B020104", "020108", 2, """{ "P": 23, "Q": 11, "G": 4, "Y": 8 }""" },

        // Ed25519.
        { "300506032B6570", new string('7', 64), 4, "\"d3d3d3d3d3d3d3d3d3d3d3d3d3d3d3d3d3d3d3d3d3c=\"" },

        // ML-DSA-44.
        { "300B0609608648016503040311", new string('1', 1312 * 2), 5, "{}" },

        // X25519.
        { "300506032B656E", new string('7', 64), 0, "null" },
        { "300406022A03", "01", 0, "null" },
    };

    [Theory]
    [MemberData(nameof(PublicKeys))]
    public async Task PublicKeyAsync(string algorithm, string key, int expectedAlgorithm, string expected)
    {
        var info = PublicKeyInfo(algorithm, key);
        var cert = await ParseCertificateAsync(MakeCertificate(info));
        var csr = await ParseRequestAsync(MakeRequest(info));

        foreach (var actual in new[] { cert, csr })
        {
            AssertField($"{expectedAlgorithm}", actual, "PublicKeyAlgorithm");
            AssertField(expected, actual, "PublicKey");
            AssertField($"\"{Convert.ToBase64String(info)}\"", actual, "RawSubjectPublicKeyInfo");
        }
    }

    [Theory]
    [InlineData("1.3.132.0.33")]
    [InlineData("1.3.132.0.34")]
    [InlineData("1.3.132.0.35")]
    public async Task EcCurvesAsync(string curve)
    {
        using var key = ECDsa.Create(ECCurve.CreateFromValue(curve));
        var expected = key.ExportParameters(false).Q;

        var cert = await ParseCertificateAsync(MakeCertificate(key.ExportSubjectPublicKeyInfo()));

        Assert.Equal(ToNumber(expected.X), cert["PublicKey"]!["X"]!.ToJsonString());
        Assert.Equal(ToNumber(expected.Y), cert["PublicKey"]!["Y"]!.ToJsonString());
    }

    [Theory]

    // Point is not on the curve.
    [InlineData(EcAlgorithm, $"04{EcX}{EcX}")]

    // Compressed point.
    [InlineData(EcAlgorithm, $"03{EcX}")]

    // Curve is secp256k1.
    [InlineData("301006072A8648CE3D020106052B8104000A", $"04{EcX}{EcY}")]

    // NULL parameters are missing.
    [InlineData("300B06092A864886F70D010101", "300A020300C1C10203010001")]

    // Negative modulus and zero exponent.
    [InlineData(RsaAlgorithm, "3006" + "0201FB" + "020103")]
    [InlineData(RsaAlgorithm, "3006" + "020105" + "020100")]

    // Ed25519 key is too short.
    [InlineData("300506032B6570", "01")]
    public async Task MalformedPublicKeyAsync(string algorithm, string key)
    {
        var info = PublicKeyInfo(algorithm, key);

        await AssertFailsAsync("crypto.x509.parse_certificates", MakeCertificate(info));
        await AssertFailsAsync("crypto.x509.parse_certificate_request", MakeRequest(info));
    }

    [Theory]
    [InlineData("300D06092A864886F70D0101040500", 2)]
    [InlineData("300D06092A864886F70D0101050500", 3)]
    [InlineData("300D06092A864886F70D01010B0500", 4)]
    [InlineData("300D06092A864886F70D01010C0500", 5)]
    [InlineData("300D06092A864886F70D01010D0500", 6)]
    [InlineData("300906072A8648CE380403", 7)]
    [InlineData("300B0609608648016503040302", 8)]
    [InlineData("300906072A8648CE3D0401", 9)]
    [InlineData(EcdsaSha256, 10)]
    [InlineData("300A06082A8648CE3D040303", 11)]
    [InlineData("300A06082A8648CE3D040304", 12)]
    [InlineData("300506032B6570", 16)]
    [InlineData("300706032B65700500", 0)]
    [InlineData("300B0609608648016503040311", 17)]
    [InlineData("300B0609608648016503040312", 18)]
    [InlineData("300B0609608648016503040313", 19)]
    [InlineData("300406022A03", 0)]
    public async Task SignatureAlgorithmAsync(string algorithm, int expected)
    {
        var identifier = Convert.FromHexString(algorithm);
        var cert = await ParseCertificateAsync(MakeCertificate(algorithm: identifier));

        AssertField($"{expected}", cert, "SignatureAlgorithm");
        AssertField($"\"{Convert.ToBase64String(identifier)}\"", cert, "RawSignatureAlgorithm");
    }

    [Theory]
    [InlineData(1, 1, 32, 13)]
    [InlineData(2, 2, 48, 14)]
    [InlineData(3, 3, 64, 15)]
    [InlineData(1, 1, 20, 0)]
    [InlineData(1, 2, 32, 0)]
    public async Task RsaPssAsync(int hash, int maskHash, int saltLength, int expected)
    {
        static byte[] Hash(int id) => Convert.FromHexString($"300D060960864801650304020{id}0500");

        var algorithm = Sequence(
            0x30,
            Convert.FromHexString("06092A864886F70D01010A"),
            Sequence(
                0x30,
                Sequence(0xA0, Hash(hash)),
                Sequence(0xA1, Sequence(0x30, Convert.FromHexString("06092A864886F70D010108"), Hash(maskHash))),
                Sequence(0xA2, [2, 1, (byte)saltLength])
                )
            );

        var cert = await ParseCertificateAsync(MakeCertificate(algorithm: algorithm));

        AssertField($"{expected}", cert, "SignatureAlgorithm");
    }

    [Fact]
    public async Task CertificateRequestAsync()
    {
        var names = Sequence(
            0x30,
            Name(2, "a.test"),
            Name(1, "a@x.io"),
            Name(6, "spiffe://x/a"),
            Name(7, "\u0001\u0002\u0003\u0004")
            );

        var extensions = Sequence(0x30, RawExtension("0603551D11", false, names), RawExtension("06022A03", true, [5, 0]));

        // Extension request and challenge password.
        var attributes = Sequence(
            0xA0,
            Sequence(0x30, Convert.FromHexString("06092A864886F70D010907"), Sequence(0x31, [0x0C, 1, 0x70])),
            Sequence(0x30, Convert.FromHexString("06092A864886F70D01090E"), Sequence(0x31, extensions))
            );

        var der = MakeRequest(attributes: attributes);
        var csr = await ParseRequestAsync(der);

        AssertField("""["a.test"]""", csr, "DNSNames");
        AssertField("""["a@x.io"]""", csr, "EmailAddresses");
        AssertField("""["1.2.3.4"]""", csr, "IPAddresses");
        AssertJson("\"x\"", csr["URIs"]![0]!["Host"]);

        AssertField(
            $$"""
            [
                { "Id": [2, 5, 29, 17], "Critical": false, "Value": "{{Convert.ToBase64String(names)}}" },
                { "Id": [1, 2, 3], "Critical": true, "Value": "BQA=" }
            ]
            """,
            csr,
            "Extensions"
            );

        // Go reads extensions as a list of names, so the second value of the critical one is its flag.
        AssertField(
            $$"""
            [{
                "Type": [1, 2, 840, 113549, 1, 9, 14],
                "Value": [[
                    { "Type": [2, 5, 29, 17], "Value": "{{Convert.ToBase64String(names)}}" },
                    { "Type": [1, 2, 3], "Value": true }
                ]]
            }]
            """,
            csr,
            "Attributes"
            );

        AssertField("0", csr, "Version");
        AssertField("null", csr, "ExtraExtensions");
        AssertField("10", csr, "SignatureAlgorithm");
        AssertField($"\"{Convert.ToBase64String(der)}\"", csr, "Raw");
        AssertField($"\"{Convert.ToBase64String(Convert.FromHexString(EcdsaSha256))}\"", csr, "RawSignatureAlgorithm");
        AssertField("\"MAA=\"", csr, "Signature");
        AssertJson("\"test\"", csr["Subject"]!["CommonName"]);

        var request = new AsnReader(der, AsnEncodingRules.DER).ReadSequence();
        AssertField($"\"{Convert.ToBase64String(request.ReadEncodedValue().Span)}\"", csr, "RawTBSCertificateRequest");
    }

    [Fact]
    public async Task EmptyCertificateRequestAsync()
    {
        var csr = await ParseRequestAsync(MakeRequest());

        foreach (var name in new[] { "Attributes", "Extensions", "DNSNames", "EmailAddresses", "IPAddresses", "URIs" })
            AssertField("null", csr, name);
    }

    [Theory]
    [InlineData("0101FF", "true")]
    [InlineData("0202012C", "300")]
    [InlineData("030203F8", """{ "Bytes": "+A==", "BitLength": 5 }""")]
    [InlineData("04020102", "\"AQI=\"")]
    [InlineData("0500", "null")]
    [InlineData("06022A03", "[1, 2, 3]")]
    [InlineData("0C02C3A9", "\"é\"")]
    [InlineData("170D3234303130323033303430355A", "\"2024-01-02T03:04:05Z\"")]
    [InlineData("3003020101", "null")]
    public async Task AttributeValueAsync(string value, string expected)
    {
        var csr = await ParseRequestAsync(MakeRequest(attributes: Attribute(value)));

        AssertField(
            $$"""[{ "Type": [1, 2, 4], "Value": [[{ "Type": [1, 2, 3], "Value": {{expected}} }]] }]""",
            csr,
            "Attributes"
            );
    }

    [Theory]
    [InlineData("0C01FF")]
    [InlineData("130140")]
    [InlineData("1601E9")]
    [InlineData("120161")]
    [InlineData("1E0141")]
    [InlineData("0209010000000000000000")]
    public async Task InvalidAttributeIsIgnoredAsync(string value)
        => AssertField("null", await ParseRequestAsync(MakeRequest(attributes: Attribute(value))), "Attributes");

    [Fact]
    public async Task MalformedCertificateRequestAsync()
    {
        const string function = "crypto.x509.parse_certificate_request";

        static byte[] Request(params byte[][] extensions) => MakeRequest(
            attributes: Sequence(
                0xA0,
                Sequence(0x30, Convert.FromHexString("06092A864886F70D01090E"), Sequence(0x31, Sequence(0x30, extensions)))
                )
            );

        var extension = RawExtension("06022A03", false, [5, 0]);

        await ParseRequestAsync(Request(extension));
        await AssertFailsAsync(function, Request(extension, extension));
        await AssertFailsAsync(function, Request(RawExtension("0603551D11", false, [5, 0])));
        await AssertFailsAsync(function, [.. MakeRequest(), 5, 0]);

        // Attributes are not optional.
        await AssertFailsAsync(function, MakeRequest(attributes: []));
    }

    [Fact]
    public async Task KeypairAsync()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=leaf", key, HashAlgorithmName.SHA256);
        using var leaf = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

        var other = MakeCertificate();

        // Blocks which are not certificates are skipped.
        var pem = $"{key.ExportSubjectPublicKeyInfoPem()}\n{leaf.ExportCertificatePem()}\n{ToPem(other)}";
        var expression = $"crypto.x509.parse_keypair(`{pem}`, `{key.ExportPkcs8PrivateKeyPem()}`)";
        var keypair = (await EvaluateAsync(expression))!;

        AssertField(
            $"""["{Convert.ToBase64String(leaf.RawData)}", "{Convert.ToBase64String(other)}"]""",
            keypair,
            "Certificate"
            );

        AssertJson((await ParseCertificateAsync(leaf.RawData)).ToJsonString(), keypair["Leaf"]);
        AssertField("null", keypair, "OCSPStaple");
        AssertField("null", keypair, "SignedCertificateTimestamps");
        AssertField("null", keypair, "SupportedSignatureAlgorithms");
    }

    [Fact]
    public async Task RsaPrecomputedValuesAsync()
    {
        using var key = RSA.Create(2048);
        var keys = await EvaluateAsync($"crypto.parse_private_keys(`{key.ExportRSAPrivateKeyPem()}`)");

        AssertField("[]", keys![0]!["Precomputed"]!, "CRTValues");
    }

    private static byte[] Sequence(byte tag, params byte[][] values)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);

        using (writer.PushSequence())
        {
            foreach (var value in values.Where(p => p.Length > 0))
                writer.WriteEncodedValue(value);
        }

        // Everything else is encoded the same way.
        var result = writer.Encode();
        result[0] = tag;
        return result;
    }

    // Values are not always text, so every character is a single byte.
    private static byte[] Name(int type, string value) => Name(type, Encoding.Latin1.GetBytes(value));

    private static byte[] Name(int type, byte[] value)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.WriteOctetString(value, new Asn1Tag(TagClass.ContextSpecific, type));
        return writer.Encode();
    }

    private static byte[][] Names(params (int Type, string Value)[] names)
        => names.Select(p => Sequence(0x30, Name(p.Type, p.Value))).ToArray();

    private static X509Extension AlternativeName(int type, byte[] value)
        => new("2.5.29.17", Sequence(0x30, Name(type, value)), false);

    private static X509Extension Extension(string oid, string value) => new(oid, Convert.FromHexString(value), false);

    private static byte[] RawExtension(string oid, bool critical, byte[] value)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.WriteOctetString(value);
        return Sequence(0x30, Convert.FromHexString(oid), critical ? [1, 1, 0xFF] : [], writer.Encode());
    }

    // Attribute 1.2.4 with a single value of type 1.2.3.
    private static byte[] Attribute(string value) => Sequence(
        0xA0,
        Sequence(
            0x30,
            Convert.FromHexString("06022A04"),
            Sequence(
                0x31,
                Sequence(0x30, Sequence(0x30, Convert.FromHexString("06022A03"), Convert.FromHexString(value)))
                )
            )
        );

    private static byte[] PublicKeyInfo(string algorithm, string key)
        => Sequence(0x30, Convert.FromHexString(algorithm), BitString(Convert.FromHexString(key)));

    private static byte[] BitString(byte[] value)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.WriteBitString(value);
        return writer.Encode();
    }

    private static byte[] DefaultPublicKey => PublicKeyInfo(EcAlgorithm, $"04{EcX}{EcY}");

    private static byte[] Subject => new X500DistinguishedName("CN=test").RawData;

    // Certificates are assembled by hand because dotnet can't create most of these. Signatures are not verified.
    private static byte[] MakeCertificate(byte[]? publicKey = null, byte[]? algorithm = null, params X509Extension[] extensions)
    {
        algorithm ??= Convert.FromHexString(EcdsaSha256);

        var rawExtensions = extensions.Select(p =>
                {
                    var writer = new AsnWriter(AsnEncodingRules.DER);
                    writer.WriteObjectIdentifier(p.Oid!.Value!);
                    return RawExtension(Convert.ToHexString(writer.Encode()), p.Critical, p.RawData);
                }
                )
            .ToArray();

        var info = Sequence(
            0x30,
            Sequence(0xA0, [2, 1, 2]),
            [2, 1, 1],
            algorithm,
            Subject,
            Sequence(0x30, UtcTime(2024), UtcTime(2034)),
            Subject,
            publicKey ?? DefaultPublicKey,
            rawExtensions.Length > 0 ? Sequence(0xA3, Sequence(0x30, rawExtensions)) : []
            );

        return Sequence(0x30, info, algorithm, BitString([0x30, 0]));
    }

    private static byte[] MakeRequest(byte[]? publicKey = null, byte[]? attributes = null) => Sequence(
        0x30,
        Sequence(0x30, [2, 1, 0], Subject, publicKey ?? DefaultPublicKey, attributes ?? Sequence(0xA0)),
        Convert.FromHexString(EcdsaSha256),
        BitString([0x30, 0])
        );

    private static byte[] UtcTime(int year)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.WriteUtcTime(new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero));
        return writer.Encode();
    }

    private static string ToPem(byte[] cert) => PemEncoding.WriteString("CERTIFICATE", cert);

    private static string ToNumber(byte[]? value)
        => new BigInteger(value, true, true).ToString(CultureInfo.InvariantCulture);

    private Task<JsonNode> ParseCertificateAsync(params X509Extension[] extensions)
        => ParseCertificateAsync(MakeCertificate(extensions: extensions));

    private async Task<JsonNode> ParseCertificateAsync(byte[] der)
        => (await EvaluateAsync($"crypto.x509.parse_certificates(`{Convert.ToBase64String(der)}`)"))![0]!;

    private async Task<JsonNode> ParseRequestAsync(byte[] der)
        => (await EvaluateAsync($"crypto.x509.parse_certificate_request(`{Convert.ToBase64String(der)}`)"))!;

    private Task AssertMalformedAsync(params X509Extension[] extensions)
        => AssertFailsAsync("crypto.x509.parse_certificates", MakeCertificate(extensions: extensions));

    private async Task AssertFailsAsync(string function, byte[] der)
        => await Assert.ThrowsAsync<OpaBuiltinException>(() => EvaluateAsync($"{function}(`{Convert.ToBase64String(der)}`)"));

    private async Task<JsonNode?> EvaluateAsync(string expression)
    {
        var result = await BuildAndEvaluate<JsonNode>($"result := {expression}", true);

        Assert.True(result.AsObject().TryGetPropertyValue("result", out var value), "Result is undefined");
        return value;
    }

    // Unlike undefined fields null ones have to be present.
    private static void AssertField(string expected, JsonNode parent, string name)
    {
        Assert.True(parent.AsObject().TryGetPropertyValue(name, out var actual), $"'{name}' is missing");
        AssertJson(expected, actual);
    }

    private static void AssertJson(string expected, JsonNode? actual)
        => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), actual), $"Expected: {expected}\nActual: {actual?.ToJsonString()}");
}