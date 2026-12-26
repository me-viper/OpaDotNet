using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;

using Microsoft.IdentityModel.Tokens;

using OpaDotNet.Wasm.Tests.Common;

namespace OpaDotNet.Wasm.Tests;

public class SdkCryptoKeysTests(ITestOutputHelper output) : SdkTestBase(output)
{
    private const string P256 = "1.2.840.10045.3.1.7";
    private const string P384 = "1.3.132.0.34";
    private const string P521 = "1.3.132.0.35";

    private const string CorruptKey = "-----BEGIN RSA PRIVATE KEY-----\nAAAA\n-----END RSA PRIVATE KEY-----";

    private const string X25519Key = """
        -----BEGIN PRIVATE KEY-----
        MC4CAQAwBQYDK2VuBCIEIAABAgMEBQYHCAkKCwwNDg8QERITFBUWFxgZGhscHR4f
        -----END PRIVATE KEY-----
        """;

    [Theory]
    [InlineData(P256, "P-256", true)]
    [InlineData(P256, "P-256", false)]
    [InlineData(P384, "P-384", true)]
    [InlineData(P384, "P-384", false)]
    [InlineData(P521, "P-521", true)]
    [InlineData(P521, "P-521", false)]
    public async Task EcKeyAsync(string curve, string curveName, bool isPkcs8)
    {
        using var key = ECDsa.Create(ECCurve.CreateFromValue(curve));
        var expected = key.ExportParameters(true);
        var pem = isPkcs8 ? key.ExportPkcs8PrivateKeyPem() : key.ExportECPrivateKeyPem();

        foreach (var input in new[] { pem, ToBase64(pem) })
        {
            var keys = (await EvaluateAsync($"crypto.parse_private_keys(`{input}`)"))!.AsArray();

            Assert.Single(keys);
            AssertEcKey(expected, keys[0]);

            var jwk = await EvaluateAsync($"crypto.x509.parse_rsa_private_key(`{input}`)");

            AssertJson(
                new JsonObject
                {
                    ["kty"] = "EC",
                    ["crv"] = curveName,
                    ["d"] = Base64UrlEncoder.Encode(expected.D),
                    ["x"] = Base64UrlEncoder.Encode(expected.Q.X),
                    ["y"] = Base64UrlEncoder.Encode(expected.Q.Y),
                },
                jwk
                );
        }
    }

    [Theory]
    [InlineData("crypto.parse_private_keys")]
    [InlineData("crypto.x509.parse_rsa_private_key")]
    public async Task MalformedKeyAsync(string function)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pem = key.ExportPkcs8PrivateKeyPem();

        await AssertFailsAsync($"{function}(`{CorruptKey}`)");
        await AssertFailsAsync($"{function}(`{pem}\n{CorruptKey}`)");

        // Key doesn't match the label.
        await AssertFailsAsync($"{function}(`{PemEncoding.WriteString("EC PRIVATE KEY", key.ExportPkcs8PrivateKey())}`)");

        byte[] trailingData = [.. key.ExportPkcs8PrivateKey(), 0];
        await AssertFailsAsync($"{function}(`{PemEncoding.WriteString("PRIVATE KEY", trailingData)}`)");
    }

    [Theory]
    [InlineData("crypto.parse_private_keys")]
    [InlineData("crypto.x509.parse_rsa_private_key")]
    public async Task UnsupportedKeyAsync(string function)
    {
        await AssertFailsAsync($"{function}(`{X25519Key}`)", "X25519 keys are not supported");
    }

    [Theory]
    [InlineData("crypto.parse_private_keys", "[]")]
    [InlineData("crypto.x509.parse_rsa_private_key", "null")]
    public async Task NoPrivateKeysAsync(string function, string expected)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        AssertJson(JsonNode.Parse(expected), await EvaluateAsync($"{function}(`{key.ExportSubjectPublicKeyInfoPem()}`)"));
        AssertJson(JsonNode.Parse(expected), await EvaluateAsync($"{function}(`YmFkc3RyaW5n`)"));
    }

    [Fact]
    public async Task InvalidInputAsync()
    {
        AssertJson(new JsonArray(), await EvaluateAsync("crypto.parse_private_keys(`nope!`)"));
        AssertJson(null, await EvaluateAsync("crypto.parse_private_keys(``)"));

        await AssertFailsAsync("crypto.x509.parse_rsa_private_key(`nope!`)");
        await AssertFailsAsync("crypto.x509.parse_rsa_private_key(``)", "input PEM data was empty");
    }

    [Fact]
    public async Task ParseRsaPrivateKeyReturnsFirstKeyOfAnyTypeAsync()
    {
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var rsa = RSA.Create(2048);

        var ecPem = ec.ExportPkcs8PrivateKeyPem();
        var rsaPem = rsa.ExportRSAPrivateKeyPem();

        AssertJson("EC", (await EvaluateAsync($"crypto.x509.parse_rsa_private_key(`{ecPem}\n{rsaPem}`)"))!["kty"]);
        AssertJson("RSA", (await EvaluateAsync($"crypto.x509.parse_rsa_private_key(`{rsaPem}\n{ecPem}`)"))!["kty"]);
    }

    [Fact]
    public async Task EmptyCertificatesAsync()
    {
        AssertJson(new JsonArray(), await EvaluateAsync("crypto.x509.parse_certificates(``)"));
    }

    [Fact]
    public async Task EcKeypairAsync()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var cert = MakeCertificate(new("CN=test", key, HashAlgorithmName.SHA256));

        var certPem = cert.ExportCertificatePem();

        string[] certs = [certPem, ToBase64(certPem), Convert.ToBase64String(cert.RawData)];

        string[] keys =
        [
            key.ExportPkcs8PrivateKeyPem(),
            key.ExportECPrivateKeyPem(),
            ToBase64(key.ExportPkcs8PrivateKeyPem()),
            Convert.ToBase64String(key.ExportPkcs8PrivateKey()),
            Convert.ToBase64String(key.ExportECPrivateKey()),
        ];

        var actual = await EvaluateAsync($"[crypto.x509.parse_keypair(c, k) | some c in {ToRego(certs)}; some k in {ToRego(keys)}]");

        Assert.Equal(certs.Length * keys.Length, actual!.AsArray().Count);

        foreach (var pair in actual.AsArray())
        {
            AssertJson(new JsonArray(Convert.ToBase64String(cert.RawData)), pair!["Certificate"]);
            AssertEcKey(key.ExportParameters(true), pair["PrivateKey"]);
        }
    }

    [Fact]
    public async Task RsaKeypairAsync()
    {
        using var key = RSA.Create(2048);
        using var cert = MakeCertificate(new("CN=test", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

        string[] keys = [Convert.ToBase64String(key.ExportPkcs8PrivateKey()), Convert.ToBase64String(key.ExportRSAPrivateKey())];

        var actual = await EvaluateAsync(
            $"[crypto.x509.parse_keypair(`{Convert.ToBase64String(cert.RawData)}`, k).PrivateKey.N | some k in {ToRego(keys)}]"
            );

        var modulus = key.ExportParameters(false).Modulus.ToBigInteger();
        Assert.Equal([modulus, modulus], actual!.AsArray().Select(p => p!.ToJsonString()));
    }

    [Fact]
    public async Task InvalidKeypairAsync()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var cert = MakeCertificate(new("CN=test", key, HashAlgorithmName.SHA256));

        var certPem = cert.ExportCertificatePem();
        var keyPem = key.ExportPkcs8PrivateKeyPem();

        await AssertFailsAsync($"crypto.x509.parse_keypair(`{certPem}`, `{other.ExportPkcs8PrivateKeyPem()}`)");
        await AssertFailsAsync($"crypto.x509.parse_keypair(`{certPem}`, `{certPem}`)");
        await AssertFailsAsync($"crypto.x509.parse_keypair(`{certPem}`, `{CorruptKey}`)");
        await AssertFailsAsync($"crypto.x509.parse_keypair(`{certPem}`, `nope!`)");
        await AssertFailsAsync($"crypto.x509.parse_keypair(`{certPem}`, ``)");
        await AssertFailsAsync($"crypto.x509.parse_keypair(`nope!`, `{keyPem}`)");
        await AssertFailsAsync($"crypto.x509.parse_keypair(``, `{keyPem}`)");
    }

    // PEM is longer than base64 encoded DER, and it used to fail for sizes close to a power of 2.
    [Fact]
    public async Task DerOfAnySizeAsync()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        var csrs = new List<string>();
        var certs = new List<string>();

        for (var size = 1; size < 1200; size += 12)
        {
            var request = new CertificateRequest("CN=test", key, HashAlgorithmName.SHA256);
            request.CertificateExtensions.Add(new X509Extension("1.2.3.4", new byte[size], false));

            using var cert = MakeCertificate(request);

            csrs.Add(Convert.ToBase64String(request.CreateSigningRequest()));
            certs.Add(Convert.ToBase64String(cert.RawData));
        }

        const string src = """
            package sdk
            import rego.v1

            csrs := count([r | some c in input.csrs; r := crypto.x509.parse_certificate_request(c).Subject.CommonName])
            certs := count([r | some c in input.certs; r := crypto.x509.parse_keypair(c, input.key)])
            """;

        var options = new WasmPolicyEngineOptions
        {
            StrictBuiltinErrors = true,
            SignatureValidation = new() { Validation = SignatureValidationType.Skip },
        };

        // Too large to be a part of the policy.
        using var eval = await Build(src, "sdk", options);
        var input = new { csrs, certs, key = key.ExportPkcs8PrivateKeyPem() };
        var actual = eval.Evaluate<object, JsonNode>(input).Result;

        AssertJson(csrs.Count, actual["csrs"]);
        AssertJson(certs.Count, actual["certs"]);
    }

    [Fact]
    public async Task CertificateRequestAsync()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=test", key, HashAlgorithmName.SHA256);
        var pem = request.CreateSigningRequestPem();

        string[] inputs = [pem, ToBase64(pem), Convert.ToBase64String(request.CreateSigningRequest())];

        AssertJson(
            new JsonArray("test", "test", "test"),
            await EvaluateAsync($"[crypto.x509.parse_certificate_request(c).Subject.CommonName | some c in {ToRego(inputs)}]")
            );

        using var cert = MakeCertificate(request);

        await AssertFailsAsync($"crypto.x509.parse_certificate_request(`{cert.ExportCertificatePem()}`)");
        await AssertFailsAsync($"crypto.x509.parse_certificate_request(`{Convert.ToBase64String(cert.RawData)}`)");
        await AssertFailsAsync("crypto.x509.parse_certificate_request(`nope!`)");
        await AssertFailsAsync("crypto.x509.parse_certificate_request(``)");
    }

    private static X509Certificate2 MakeCertificate(CertificateRequest request)
        => request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

    private static string ToBase64(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value));

    private static string ToRego(IEnumerable<string> values) => JsonSerializer.Serialize(values);

    private async Task<JsonNode?> EvaluateAsync(string expression)
    {
        var result = await BuildAndEvaluate<JsonNode>($"import rego.v1\nresult := {expression}", true);

        Assert.True(result.AsObject().TryGetPropertyValue("result", out var value), "Result is undefined");
        return value;
    }

    private async Task AssertFailsAsync(string expression, string? expectedError = null)
    {
        var ex = await Assert.ThrowsAsync<OpaBuiltinException>(() => EvaluateAsync(expression));

        if (expectedError != null)
            Assert.Contains(expectedError, ex.Message);
    }

    private static void AssertEcKey(ECParameters expected, JsonNode? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected.D.ToBigInteger(), actual["D"]!.ToJsonString());
        Assert.Equal(expected.Q.X.ToBigInteger(), actual["X"]!.ToJsonString());
        Assert.Equal(expected.Q.Y.ToBigInteger(), actual["Y"]!.ToJsonString());
    }

    private static void AssertJson(JsonNode? expected, JsonNode? actual)
        => Assert.True(JsonNode.DeepEquals(expected, actual), $"Expected: {expected?.ToJsonString()}\nActual: {actual?.ToJsonString()}");
}

file static class BigIntegerExtensions
{
    public static string ToBigInteger(this byte[]? value)
        => new BigInteger(value, true, true).ToString(CultureInfo.InvariantCulture);
}