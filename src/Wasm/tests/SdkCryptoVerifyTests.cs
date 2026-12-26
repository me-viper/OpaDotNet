using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using OpaDotNet.Wasm.Tests.Common;

namespace OpaDotNet.Wasm.Tests;

public sealed class SdkCryptoVerifyTests : SdkTestBase, IDisposable
{
    private const string ServerAuth = "1.3.6.1.5.5.7.3.1";
    private const string ClientAuth = "1.3.6.1.5.5.7.3.2";
    private const string AnyUsage = "2.5.29.37.0";

    private readonly List<IDisposable> _disposables = [];

    private readonly TestCert _root;

    private readonly TestCert _intermediate;

    public SdkCryptoVerifyTests(ITestOutputHelper output) : base(output)
    {
        _root = Issue("Root", null, isCa: true);
        _intermediate = Issue("Intermediate", _root, isCa: true);
    }

    public void Dispose() => _disposables.ForEach(p => p.Dispose());

    [Fact]
    public async Task ReturnsChainStartingFromLeafAsync()
    {
        var leaf = Issue("Leaf", _intermediate, usages: [ServerAuth]);

        await AssertValidAsync(Pem(_root, _intermediate, leaf), "Leaf", "Intermediate", "Root");
    }

    [Fact]
    public async Task OmitsUnusedCertificatesAsync()
    {
        var unused = Issue("Unused", _root, isCa: true);
        var leaf = Issue("Leaf", _intermediate);

        await AssertValidAsync(Pem(_root, unused, _intermediate, leaf), "Leaf", "Intermediate", "Root");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(true, ServerAuth)]
    [InlineData(true, ServerAuth, ClientAuth)]
    [InlineData(true, AnyUsage)]
    [InlineData(false, ClientAuth)]
    public async Task LeafKeyUsageAsync(bool isValid, params string[] usages)
    {
        var leaf = Issue("Leaf", _intermediate, usages: usages);
        var certs = Pem(_root, _intermediate, leaf);

        if (isValid)
            await AssertValidAsync(certs, "Leaf", "Intermediate", "Root");
        else
            await AssertInvalidAsync(certs);
    }

    [Fact]
    public async Task IntermediateKeyUsageAsync()
    {
        var intermediate = Issue("ClientIntermediate", _root, isCa: true, usages: [ClientAuth]);
        var leaf = Issue("Leaf", intermediate, usages: [ServerAuth]);

        await AssertInvalidAsync(Pem(_root, intermediate, leaf));
    }

    [Fact]
    public async Task Sha1LeafAsync()
    {
        var leaf = Issue("Leaf", _intermediate, hash: HashAlgorithmName.SHA1);

        await AssertInvalidAsync(Pem(_root, _intermediate, leaf));
    }

    [Fact]
    public async Task Sha1IntermediateAsync()
    {
        var intermediate = Issue("Sha1Intermediate", _root, isCa: true, hash: HashAlgorithmName.SHA1);
        var leaf = Issue("Leaf", intermediate);

        await AssertInvalidAsync(Pem(_root, intermediate, leaf));
    }

    [Theory]
    [InlineData("SHA256", true)]
    [InlineData("SHA1", false)]
    public async Task RsaPssAsync(string hash, bool isValid)
    {
        using var key = RSA.Create(2048);
        var root = IssueRsa("RsaRoot", key, key, null, hash);

        using var leafKey = RSA.Create(2048);
        var leaf = IssueRsa("RsaLeaf", leafKey, key, root, hash);

        var certs = $"{root.ExportCertificatePem()}\n{leaf.ExportCertificatePem()}";

        if (isValid)
            await AssertValidAsync(certs, "RsaLeaf", "RsaRoot");
        else
            await AssertInvalidAsync(certs);
    }

    [Fact]
    public async Task ExpiredLeafAsync()
    {
        var leaf = Issue("Leaf", _intermediate, notAfter: DateTimeOffset.UtcNow.AddDays(-1));

        await AssertInvalidAsync(Pem(_root, _intermediate, leaf));
    }

    [Fact]
    public async Task IntermediateAsTrustAnchorAsync()
    {
        var leaf = Issue("Leaf", _intermediate);

        await AssertValidAsync(Pem(_intermediate, leaf), "Leaf", "Intermediate");
    }

    [Fact]
    public async Task IntermediateAsTrustAnchorExpiredLeafAsync()
    {
        var leaf = Issue("Leaf", _intermediate, notAfter: DateTimeOffset.UtcNow.AddDays(-1));

        await AssertInvalidAsync(Pem(_intermediate, leaf));
    }

    [Fact]
    public async Task ExpiredIntermediateAsTrustAnchorAsync()
    {
        var anchor = Issue("Expired", _root, isCa: true, notAfter: DateTimeOffset.UtcNow.AddDays(-1));
        var leaf = Issue("Leaf", anchor);

        await AssertInvalidAsync(Pem(anchor, leaf));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TrustAnchorPathLengthAsync(bool isSelfSignedAnchor)
    {
        var anchor = Issue("Anchor", isSelfSignedAnchor ? null : _root, isCa: true, pathLength: 0);
        var intermediate = Issue("Nested", anchor, isCa: true);
        var leaf = Issue("Leaf", intermediate);
        var directLeaf = Issue("DirectLeaf", anchor);

        await AssertInvalidAsync(Pem(anchor, intermediate, leaf));
        await AssertValidAsync(Pem(anchor, directLeaf), "DirectLeaf", "Anchor");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TrustAnchorKeyUsageAsync(bool isSelfSignedAnchor)
    {
        var keyUsage = new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true);
        var anchor = Issue("Anchor", isSelfSignedAnchor ? null : _root, isCa: true, extension: keyUsage);
        var leaf = Issue("Leaf", anchor);

        await AssertInvalidAsync(Pem(anchor, leaf));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TrustAnchorNameConstraintsAsync(bool isSelfSignedAnchor)
    {
        // Permitted subtree: DNS "a.test".
        var constraints = new X509Extension("2.5.29.30", Convert.FromHexString("300CA00A30088206612E74657374"), true);
        var anchor = Issue("Anchor", isSelfSignedAnchor ? null : _root, isCa: true, extension: constraints);
        var permitted = Issue("Permitted", anchor, extension: DnsName("www.a.test"));
        var forbidden = Issue("Forbidden", anchor, extension: DnsName("www.b.test"));

        await AssertInvalidAsync(Pem(anchor, forbidden));

        // Unlike OPA name constraints are not supported for trust anchors which are not self-signed.
        if (isSelfSignedAnchor)
            await AssertValidAsync(Pem(anchor, permitted), "Permitted", "Anchor");
        else
            await AssertInvalidAsync(Pem(anchor, permitted));
    }

    [Fact]
    public async Task IntermediateNameConstraintsAsync()
    {
        var constraints = new X509Extension("2.5.29.30", Convert.FromHexString("300CA00A30088206612E74657374"), true);
        var constrained = Issue("Constrained", _intermediate, isCa: true, extension: constraints);
        var forbidden = Issue("Forbidden", constrained, extension: DnsName("www.b.test"));

        await AssertInvalidAsync(Pem(_root, _intermediate, constrained, forbidden));
        await AssertInvalidAsync(Pem(_intermediate, constrained, forbidden));
    }

    // Leaf names the trust anchor as its issuer but is signed with another key.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ForgedLeafAsync(bool isSelfSignedAnchor)
    {
        var anchor = isSelfSignedAnchor ? _root : _intermediate;
        var forgedIssuer = Issue(anchor.Name, isSelfSignedAnchor ? null : _root, isCa: true);
        var leaf = Issue("Leaf", forgedIssuer);

        await AssertInvalidAsync(Pem(anchor, leaf));
        await AssertInvalidAsync(Pem(anchor, forgedIssuer, leaf));
    }

    [Fact]
    public async Task UnrelatedTrustAnchorAsync()
    {
        var anchor = Issue("Unrelated", _root, isCa: true);
        var leaf = Issue("Leaf", _intermediate);

        await AssertInvalidAsync(Pem(anchor, leaf));
        await AssertInvalidAsync(Pem(anchor, _intermediate, leaf));
        await AssertInvalidAsync(Pem(anchor, _root, _intermediate, leaf));
    }

    [Fact]
    public async Task IssuerIsNotCaAsync()
    {
        var notCa = Issue("NotCa", _root);
        var leaf = Issue("Leaf", notCa);

        await AssertInvalidAsync(Pem(_root, notCa, leaf));
        await AssertInvalidAsync(Pem(notCa, leaf));
    }

    [Fact]
    public async Task DoesNotDownloadIntermediatesAsync()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/issuer.cer";
        var leaf = Issue("Leaf", _intermediate, issuerUrl: url);

        await AssertInvalidAsync(Pem(_root, leaf));
        Assert.False(listener.Pending(), "Certificate triggered network request");
    }

    [Fact]
    public async Task PemWithPrivateKeyAsync()
    {
        var leaf = Issue("Leaf", _intermediate);

        await AssertInvalidAsync($"{Pem(_root, _intermediate, leaf)}\n{leaf.Key.ExportPkcs8PrivateKeyPem()}");
    }

    [Fact]
    public async Task EncodedChainAsync()
    {
        var leaf = Issue("Leaf", _intermediate);
        TestCert[] certs = [_root, _intermediate, leaf];
        var der = certs.SelectMany(p => p.Cert.RawData).ToArray();

        await AssertValidAsync(Convert.ToBase64String(der), "Leaf", "Intermediate", "Root");
        await AssertValidAsync(Convert.ToBase64String(Encoding.UTF8.GetBytes(Pem(certs))), "Leaf", "Intermediate", "Root");
        await AssertInvalidAsync(Convert.ToBase64String(der[..^1]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("nope!")]
    [InlineData("YmFkc3RyaW5n")]
    [InlineData("-----BEGIN CERTIFICATE-----\nAAAA\n-----END CERTIFICATE-----")]
    [InlineData("-----BEGIN CERTIFICATE-----")]
    public async Task MalformedInputAsync(string certs)
    {
        await AssertInvalidAsync(certs);
    }

    [Theory]
    [InlineData("{}", ServerAuth, true)]
    [InlineData("{}", ClientAuth, false)]
    [InlineData("""{"KeyUsages": []}""", ServerAuth, true)]
    [InlineData("""{"KeyUsages": []}""", ClientAuth, false)]
    [InlineData("""{"KeyUsages": [1]}""", ClientAuth, false)]
    [InlineData("""{"KeyUsages": ["KeyUsageClientAuth"]}""", ClientAuth, true)]
    [InlineData("""{"KeyUsages": {"KeyUsageClientAuth"}}""", ClientAuth, true)]
    [InlineData("""{"KeyUsages": ["KeyUsageClientAuth"]}""", ServerAuth, false)]
    [InlineData("""{"KeyUsages": ["KeyUsageServerAuth", "KeyUsageClientAuth"]}""", ClientAuth, true)]
    [InlineData("""{"KeyUsages": ["KeyUsageCodeSigning"]}""", "1.3.6.1.5.5.7.3.3", true)]
    [InlineData("""{"KeyUsages": ["KeyUsageCodeSigning"]}""", AnyUsage, true)]
    [InlineData("""{"KeyUsages": ["KeyUsageAny"]}""", ClientAuth, true)]
    [InlineData("""{"KeyUsages": ["KeyUsageAny"]}""", "1.2.3.4", true)]
    public async Task KeyUsagesOptionAsync(string options, string leafUsage, bool isValid)
    {
        var leaf = Issue("Leaf", _intermediate, usages: [leafUsage]);
        var certs = Pem(_root, _intermediate, leaf);

        if (isValid)
            await AssertValidWithOptionsAsync(certs, options, "Leaf", "Intermediate", "Root");
        else
            await AssertInvalidAsync(certs, options);
    }

    [Fact]
    public async Task KeyUsagesOptionRequiresSameUsageInWholeChainAsync()
    {
        var intermediate = Issue("ClientIntermediate", _root, isCa: true, usages: [ClientAuth]);
        var leaf = Issue("Leaf", intermediate, usages: [ServerAuth]);

        await AssertInvalidAsync(
            Pem(_root, intermediate, leaf),
            """{"KeyUsages": ["KeyUsageServerAuth", "KeyUsageClientAuth"]}"""
            );
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("a.test", true)]
    [InlineData("A.TEST", true)]
    [InlineData("a.test.", true)]
    [InlineData("\\\"a.test\\\"", true)]
    [InlineData("www.b.test", true)]
    [InlineData("b.test", false)]
    [InlineData("x.www.b.test", false)]
    [InlineData("*.b.test", true)]
    [InlineData("*.a.test", false)]
    [InlineData("other.test", false)]
    [InlineData("Leaf", false)]
    [InlineData("å.test", false)]
    [InlineData("10.0.0.1", true)]
    [InlineData("[10.0.0.1]", true)]
    [InlineData("::ffff:10.0.0.1", true)]
    [InlineData("10.0.0.2", false)]
    [InlineData("10.1", false)]
    [InlineData("[2001:DB8::1]", true)]
    [InlineData("2001:db8::1%eth0", true)]
    [InlineData("2001:db8::1%", false)]
    [InlineData("10.0.0.1%eth0", false)]
    [InlineData("2001:db8::2", false)]
    public async Task DnsNameOptionAsync(string name, bool isValid)
    {
        var builder = new SubjectAlternativeNameBuilder();
        builder.AddDnsName("a.test");
        builder.AddDnsName("*.b.test");
        builder.AddIpAddress(IPAddress.Parse("10.0.0.1"));
        builder.AddIpAddress(IPAddress.Parse("2001:db8::1"));

        var certs = Pem(_root, _intermediate, Issue("Leaf", _intermediate, extension: builder.Build()));
        var options = $$"""{"DNSName": "{{name}}"}""";

        if (isValid)
            await AssertValidWithOptionsAsync(certs, options, "Leaf", "Intermediate", "Root");
        else
            await AssertInvalidAsync(certs, options);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CurrentTimeOptionAsync(bool isSelfSignedAnchor)
    {
        var expired = Issue("Leaf", _intermediate, notAfter: DateTimeOffset.UtcNow.AddDays(-5));
        var certs = isSelfSignedAnchor ? Pem(_root, _intermediate, expired) : Pem(_intermediate, expired);
        string[] names = isSelfSignedAnchor ? ["Leaf", "Intermediate", "Root"] : ["Leaf", "Intermediate"];

        await AssertInvalidAsync(certs, "{}");
        await AssertInvalidAsync(certs, """{"CurrentTime": 0}""");
        await AssertInvalidAsync(certs, At(expired.Cert.NotBefore.AddMinutes(-1)));
        await AssertValidWithOptionsAsync(certs, At(expired.Cert.NotBefore.AddMinutes(1)), names);
        await AssertValidWithOptionsAsync(certs, At(expired.Cert.NotAfter.AddMinutes(-1)), names);
        await AssertInvalidAsync(certs, At(expired.Cert.NotAfter.AddMinutes(1)));

        static string At(DateTime time)
            => $$"""{"CurrentTime": {{(time.ToUniversalTime() - DateTime.UnixEpoch).Ticks * TimeSpan.NanosecondsPerTick}}}""";
    }

    [Fact]
    public async Task CombinedOptionsAsync()
    {
        var leaf = Issue("Leaf", _intermediate, usages: [ClientAuth], extension: DnsName("a.test"));
        var certs = Pem(_root, _intermediate, leaf);

        await AssertValidWithOptionsAsync(
            certs,
            """
            {
                "DNSName": "a.test",
                "KeyUsages": ["KeyUsageClientAuth"],
                "CurrentTime": time.now_ns(),
                "MaxConstraintComparisons": 1
            }
            """,
            "Leaf",
            "Intermediate",
            "Root"
            );

        await AssertInvalidAsync(certs, """{"DNSName": "b.test", "KeyUsages": ["KeyUsageClientAuth"]}""");
    }

    [Theory]
    [InlineData("""{"Unknown": 1}""", "invalid key option")]
    [InlineData("""{"dnsname": "a.test"}""", "invalid key option")]
    [InlineData("""{"DNSName": 1}""", "'DNSName' should be a string")]
    [InlineData("""{"DNSName": null}""", "'DNSName' should be a string")]
    [InlineData("""{"CurrentTime": "1"}""", "'CurrentTime' should be a number")]
    [InlineData("""{"CurrentTime": 1.5}""", "'CurrentTime' should be a valid int64 number")]
    [InlineData("""{"MaxConstraintComparisons": true}""", "'MaxConstraintComparisons' should be a number")]
    [InlineData("""{"KeyUsages": "KeyUsageAny"}""", "'KeyUsages' should be an Array or Set")]
    [InlineData("""{"KeyUsages": ["KeyUsageAny", "Bad", "Worse"]}""", "invalid entries for 'KeyUsages' found: [Bad Worse]")]
    public async Task InvalidOptionsAsync(string options, string expectedError)
    {
        var certs = Pem(_root, _intermediate, Issue("Leaf", _intermediate));

        var ex = await Assert.ThrowsAsync<OpaBuiltinException>(() => VerifyAsync(certs, options));
        Assert.Contains(expectedError, ex.Message);

        // Options are not validated if certificates are malformed.
        await AssertInvalidAsync("nope!", options);
    }

    private record VerifyResult(bool Valid, string[] Names);

    private Task AssertValidAsync(string certs, params string[] expectedNames)
        => AssertValidWithOptionsAsync(certs, null, expectedNames);

    private async Task AssertValidWithOptionsAsync(string certs, string? options, params string[] expectedNames)
    {
        var result = await VerifyAsync(certs, options);

        Assert.True(result.Valid);
        Assert.Equal(expectedNames, result.Names);
    }

    private async Task AssertInvalidAsync(string certs, string? options = null)
    {
        var result = await VerifyAsync(certs, options);

        Assert.False(result.Valid);
        Assert.Empty(result.Names);
    }

    private async Task<VerifyResult> VerifyAsync(string certs, string? options = null)
    {
        var call = options == null
            ? $"parse_and_verify_certificates(`{certs}`)"
            : $"parse_and_verify_certificates_with_options(`{certs}`, {options})";

        var src = $$"""
            import rego.v1

            result := crypto.x509.{{call}}
            valid := result[0]
            names := [c.Subject.CommonName | some c in result[1]]
            """;

        // Failed verification must never be reported as an error.
        return await BuildAndEvaluate<VerifyResult>(src, true);
    }

    private sealed record TestCert(string Name, X509Certificate2 Cert, ECDsa Key);

    private static string Pem(params TestCert[] certs) => string.Join('\n', certs.Select(p => p.Cert.ExportCertificatePem()));

    private TestCert Issue(
        string name,
        TestCert? issuer,
        bool isCa = false,
        string[]? usages = null,
        HashAlgorithmName? hash = null,
        DateTimeOffset? notAfter = null,
        string? issuerUrl = null,
        int? pathLength = null,
        X509Extension? extension = null)
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        _disposables.Add(key);

        var request = new CertificateRequest($"CN={name}", key, hash ?? HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(isCa, pathLength != null, pathLength ?? 0, true));

        if (extension != null)
            request.CertificateExtensions.Add(extension);

        if (usages?.Length > 0)
        {
            var oids = new OidCollection();

            foreach (var usage in usages)
                oids.Add(new Oid(usage));

            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(oids, false));
        }

        if (issuerUrl != null)
            request.CertificateExtensions.Add(new X509AuthorityInformationAccessExtension(null, [issuerUrl]));

        var generator = X509SignatureGenerator.CreateForECDsa(issuer?.Key ?? key);

        if (hash == HashAlgorithmName.SHA1)
            generator = new Sha1SignatureGenerator(generator, "300906072A8648CE3D0401");

        var cert = Sign(request, generator, issuer?.Cert.SubjectName, notAfter);

        return new(name, cert, key);
    }

    private X509Certificate2 IssueRsa(string name, RSA key, RSA signingKey, X509Certificate2? issuer, string hash)
    {
        var hashName = new HashAlgorithmName(hash);
        var request = new CertificateRequest($"CN={name}", key, hashName, RSASignaturePadding.Pss);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(issuer == null, false, 0, true));

        var generator = X509SignatureGenerator.CreateForRSA(signingKey, RSASignaturePadding.Pss);

        // SHA-1 is the default, so parameters are empty.
        if (hashName == HashAlgorithmName.SHA1)
            generator = new Sha1SignatureGenerator(generator, "300D06092A864886F70D01010A3000");

        return Sign(request, generator, issuer?.SubjectName, null);
    }

    private static X509Extension DnsName(string name)
    {
        var builder = new SubjectAlternativeNameBuilder();
        builder.AddDnsName(name);
        return builder.Build();
    }

    // Built-in generators refuse to issue SHA-1 certificates.
    private sealed class Sha1SignatureGenerator(X509SignatureGenerator inner, string algorithmIdentifier) : X509SignatureGenerator
    {
        protected override PublicKey BuildPublicKey() => inner.PublicKey;

        public override byte[] GetSignatureAlgorithmIdentifier(HashAlgorithmName hashAlgorithm)
            => Convert.FromHexString(algorithmIdentifier);

        public override byte[] SignData(byte[] data, HashAlgorithmName hashAlgorithm)
            => inner.SignData(data, HashAlgorithmName.SHA1);
    }

    private X509Certificate2 Sign(
        CertificateRequest request,
        X509SignatureGenerator generator,
        X500DistinguishedName? issuerName,
        DateTimeOffset? notAfter)
    {
        var cert = request.Create(
            issuerName ?? request.SubjectName,
            generator,
            DateTimeOffset.UtcNow.AddDays(-10),
            notAfter ?? DateTimeOffset.UtcNow.AddDays(10),
            RandomNumberGenerator.GetBytes(8)
            );

        _disposables.Add(cert);
        return cert;
    }
}