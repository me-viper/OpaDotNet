using System.Buffers.Text;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using Microsoft.IdentityModel.Tokens;

using OpaDotNet.Wasm.GoCompat;
using OpaDotNet.Wasm.Internal;
using OpaDotNet.Wasm.Validation;

namespace OpaDotNet.Wasm.Tests;

public class BundleSignatureCompatTests
{
    private const string Secret = "secret";

    private const string Data = """{"v":1}""";

    private static readonly byte[] Policy = File.ReadAllBytes("./TestData/signature/policy.wasm");

    private static SignatureValidationOptions HmacOptions => new()
    {
        Validation = SignatureValidationType.Required,
        SigningAlgorithm = "HS256",
        VerificationKey = Secret,
    };

    private static object Sign(string name, string canonicalContent) => Sign(name, Encoding.UTF8.GetBytes(canonicalContent));

    private static object Sign(string name, byte[] content)
        => new { name, hash = Convert.ToHexStringLower(SHA256.HashData(content)), algorithm = "SHA-256" };

    private static string MakeToken(
        object payload,
        string alg = "HS256",
        Func<byte[], byte[]>? sign = null,
        string? kid = null)
    {
        sign ??= p => HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), p);

        var header = kid == null
            ? JsonSerializer.SerializeToUtf8Bytes(new { alg })
            : JsonSerializer.SerializeToUtf8Bytes(new { alg, kid });

        var data = $"{Base64Url.EncodeToString(header)}.{Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(payload))}";
        return $"{data}.{Base64Url.EncodeToString(sign(Encoding.UTF8.GetBytes(data)))}";
    }

    private static string DefaultToken(string alg = "HS256", Func<byte[], byte[]>? sign = null, string? kid = null)
        => MakeToken(new { files = new[] { Sign("policy.wasm", Policy), Sign("data.json", Data) } }, alg, sign, kid);

    private static string Signatures(string token) => JsonSerializer.Serialize(new { signatures = new[] { token } });

    // BundleWriter normalizes names, so it can't be used here.
    private static MemoryStream MakeBundle(params (string Name, byte[] Content)[] entries)
    {
        var result = new MemoryStream();

        using (var gzip = new GZipStream(result, CompressionMode.Compress, true))
            using (var writer = new TarWriter(gzip))
            {
                foreach (var (name, content) in entries)
                {
                    using var ms = new MemoryStream(content);
                    writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = ms });
                }
            }

        result.Position = 0;
        return result;
    }

    private static MemoryStream MakeSignedBundle(string token, params (string Name, string Content)[] entries)
    {
        return MakeBundle(
            [
                ("/policy.wasm", Policy),
                ("/.signatures.json", Encoding.UTF8.GetBytes(Signatures(token))),
                .. entries.Select(p => (p.Name, Encoding.UTF8.GetBytes(p.Content))),
            ]
            );
    }

    private static void Load(Stream bundle, SignatureValidationOptions options)
    {
        using (bundle)
        {
            using var factory = new OpaBundleEvaluatorFactory(bundle, new() { SignatureValidation = options });
            using var evaluator = factory.Create();
        }
    }

    private static void AssertInvalid(Stream bundle, SignatureValidationOptions options)
        => Assert.ThrowsAny<BundleSignatureValidationException>(() => Load(bundle, options));

    [Theory]
    [InlineData("/data.json")]
    [InlineData("data.json")]
    public void Valid(string dataName) => Load(MakeSignedBundle(DefaultToken(), (dataName, Data)), HmacOptions);

    [Theory]
    [InlineData("xdata.json")]
    [InlineData("//data.json")]
    [InlineData("/Data.json")]
    public void RenamedEntry(string name)
        => AssertInvalid(MakeSignedBundle(DefaultToken(), (name, Data)), HmacOptions);

    [Fact]
    public void RemovedEntry() => AssertInvalid(MakeSignedBundle(DefaultToken()), HmacOptions);

    [Fact]
    public void TamperedDuplicateEntry()
        => AssertInvalid(MakeSignedBundle(DefaultToken(), ("/data.json", Data), ("data.json", "{}")), HmacOptions);

    [Fact]
    public void DuplicateProperties()
        => AssertInvalid(MakeSignedBundle(DefaultToken(), ("/data.json", """{"v":2,"v":1}""")), HmacOptions);

    [Fact]
    public void UnsignedBundle()
    {
        AssertInvalid(MakeBundle(("/policy.wasm", Policy)), HmacOptions);
        AssertInvalid(MakeBundle(("/policy.wasm", Policy)), new() { Validation = SignatureValidationType.Required });
        AssertInvalid(MakeBundle(("/policy.wasm", Policy)), new() { VerificationKey = Secret });
        AssertInvalid(MakeBundle(("/policy.wasm", Policy)), new() { VerificationKeyPath = "key.pem" });

        Load(MakeBundle(("/policy.wasm", Policy)), new());

        Load(
            MakeBundle(("/policy.wasm", Policy)),
            new() { VerificationKey = Secret, Validation = SignatureValidationType.Skip }
            );
    }

    [Fact]
    public void Rsa()
    {
        using var rsa = RSA.Create(2048);
        var key = rsa.ExportSubjectPublicKeyInfoPem();

        Check("RS256", p => rsa.SignData(p, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        Check("RS512", p => rsa.SignData(p, HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1));
        Check("PS256", p => rsa.SignData(p, HashAlgorithmName.SHA256, RSASignaturePadding.Pss));

        // Public key must never be accepted as HMAC secret.
        var hmacToken = DefaultToken(sign: p => HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), p));
        AssertInvalid(MakeSignedBundle(hmacToken, ("/data.json", Data)), new() { VerificationKey = key });

        void Check(string alg, Func<byte[], byte[]> sign)
        {
            Load(
                MakeSignedBundle(DefaultToken(alg, sign), ("/data.json", Data)),
                new() { SigningAlgorithm = alg, VerificationKey = key }
                );
        }
    }

    [Fact]
    public void Ecdsa()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var token = DefaultToken("ES256", p => ecdsa.SignData(p, HashAlgorithmName.SHA256));

        using var cert = new CertificateRequest("CN=test", ecdsa, HashAlgorithmName.SHA256)
            .CreateSelfSigned(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));

        Load(MakeSignedBundle(token, ("/data.json", Data)), Options(ecdsa.ExportSubjectPublicKeyInfoPem()));
        Load(MakeSignedBundle(token, ("/data.json", Data)), Options(cert.ExportCertificatePem()));

        using var otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        AssertInvalid(MakeSignedBundle(token, ("/data.json", Data)), Options(otherKey.ExportSubjectPublicKeyInfoPem()));

        using var otherCurve = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        AssertInvalid(MakeSignedBundle(token, ("/data.json", Data)), Options(otherCurve.ExportSubjectPublicKeyInfoPem()));

        using var rsa = RSA.Create(2048);
        AssertInvalid(MakeSignedBundle(token, ("/data.json", Data)), Options(rsa.ExportSubjectPublicKeyInfoPem()));

        static SignatureValidationOptions Options(string key) => new() { SigningAlgorithm = "ES256", VerificationKey = key };
    }

    [Fact]
    public void SecurityKeyHelpersEcdsa()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        Assert.True(SecurityKeyHelpers.TryReadPemKey(ecdsa.ExportSubjectPublicKeyInfoPem(), out var key));

        var ecKey = Assert.IsType<ECDsaSecurityKey>(key);
        using var publicKey = ecKey.ECDsa;

        Assert.Equal(ecdsa.ExportSubjectPublicKeyInfo(), publicKey.ExportSubjectPublicKeyInfo());
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData("", null, true)]
    [InlineData("write", "write", true)]
    [InlineData("write", null, false)]
    [InlineData("write", "read", false)]
    [InlineData(null, "write", false)]
    public void Scope(string? tokenScope, string? scope, bool isValid)
    {
        var files = new[] { Sign("policy.wasm", Policy) };
        var token = MakeToken(tokenScope == null ? new { files } : new { files, scope = tokenScope });

        var options = new SignatureValidationOptions { SigningAlgorithm = "HS256", VerificationKey = Secret, Scope = scope };

        if (isValid)
            Load(MakeSignedBundle(token), options);
        else
            AssertInvalid(MakeSignedBundle(token), options);
    }

    [Fact]
    public void KeyId()
    {
        Load(MakeSignedBundle(DefaultToken(kid: "default"), ("/data.json", Data)), HmacOptions);
        AssertInvalid(MakeSignedBundle(DefaultToken(kid: "wrong"), ("/data.json", Data)), HmacOptions);
    }

    [Fact]
    public void LargeToken()
    {
        var files = Enumerable.Range(0, 3000).Select(p => Sign($"file{p}.rego", "x"));
        var token = MakeToken(new { files = files.Append(Sign("policy.wasm", Policy)) });

        Load(MakeSignedBundle(token, [.. Enumerable.Range(0, 3000).Select(p => ($"/file{p}.rego", "x"))]), HmacOptions);
    }

    [Theory]
    [InlineData("foo/data.json", """{ "b": 1.0, "a": [ ] }""", """{"a":[],"b":1.0}""")]
    [InlineData("foo/data.yaml", "b: 1\na: [x]\n", """{"a":["x"],"b":1}""")]
    [InlineData("data.yml", "b: 1\n", """{"b":1}""")]
    [InlineData("foo/.manifest", """{ "b": 1 }""", """{"b":1}""")]
    [InlineData("foo/other.json", """{ "b": 1 }""", """{ "b": 1 }""")]
    [InlineData("other.yaml", "b: 1\n", "b: 1\n")]
    [InlineData("empty.txt", "", "")]
    public void HashedContent(string name, string content, string hashedContent)
    {
        var token = MakeToken(new { files = new[] { Sign("policy.wasm", Policy), Sign(name, hashedContent) } });
        Load(MakeSignedBundle(token, ($"/{name}", content)), HmacOptions);
    }

    [Theory]
    [InlineData("""{ "b": 1e2, "a": [ 1.0, null, true ] }""", """{"a":[1.0,null,true],"b":1e2}""")]
    [InlineData("""{"\ud83d\ude00":1,"\uff5e":2}""", "{\"\uff5e\":2,\"\ud83d\ude00\":1}")]
    [InlineData("""["\u00a0\u007f<&>\u017e\/"]""", "[\"\u00a0\u007f<&>\u017e/\"]")]
    [InlineData("""["\u0008\u000c\n\r\t\"\\\u001B\u2028\u2029"]""", """["\b\f\n\r\t\"\\\u001b\u2028\u2029"]""")]
    public void CanonicalJson(string json, string expected)
    {
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(expected, Encoding.UTF8.GetString(GoCanonicalJson.GetBytes(doc.RootElement)));
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("a.b.c")]
    [InlineData("a.b.c.d.e")]
    [InlineData("")]
    public void MalformedToken(string token) => AssertInvalid(MakeSignedBundle(token), HmacOptions);

    [Theory]
    [InlineData("{oops")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"signatures":null}""")]
    [InlineData("""{"signatures":[null]}""")]
    public void MalformedSignatures(string signatures)
        => AssertInvalid(
            MakeBundle(("/policy.wasm", Policy), ("/.signatures.json", Encoding.UTF8.GetBytes(signatures))),
            HmacOptions
            );

    [Fact]
    public void MalformedKey()
    {
        using var rsa = RSA.Create(2048);
        var token = DefaultToken("RS256", p => rsa.SignData(p, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

        AssertInvalid(MakeSignedBundle(token, ("/data.json", Data)), new() { VerificationKey = "garbage" });
        AssertInvalid(MakeSignedBundle(token, ("/data.json", Data)), new() { VerificationKeyPath = "does-not-exist.pem" });
    }

    [Fact]
    public void EmptyVerificationKey()
    {
        using var bundle = File.OpenRead("./TestData/signature/ok.tar.gz");

        Load(
            bundle,
            new() { VerificationKey = string.Empty, VerificationKeyPath = "./TestData/signature/rsa_pub.pem" }
            );
    }

    [Fact]
    public void CachedBundleIsValidatedByConstructor()
    {
        var cache = Directory.CreateTempSubdirectory();

        try
        {
            using var bundle = MakeBundle(("/policy.wasm", Policy));
            var options = new WasmPolicyEngineOptions { CachePath = cache.FullName, SignatureValidation = HmacOptions };

            Assert.Throws<BundleSignatureValidationException>(() => new OpaBundleEvaluatorFactory(bundle, options));
            Assert.Empty(cache.GetFileSystemInfos());
        }
        finally
        {
            cache.Delete(true);
        }
    }

    [Fact]
    public void ExcludePattern()
    {
        var options = new SignatureValidationOptions
        {
            SigningAlgorithm = "HS256",
            VerificationKey = Secret,
            ExcludeFiles = new HashSet<string> { "docs/*.md" },
        };

        Load(MakeSignedBundle(DefaultToken(), ("/data.json", Data), ("/docs/a.md", "x")), options);
        AssertInvalid(MakeSignedBundle(DefaultToken(), ("/data.json", Data), ("/docs/b/a.md", "x")), options);
    }

    [Theory]
    [InlineData("*", "abc", true)]
    [InlineData("*", "a/b", false)]
    [InlineData("*/*", "a/b", true)]
    [InlineData("a*b*c", "a1b2b3c", true)]
    [InlineData("a*b", "abc", false)]
    [InlineData("a?c", "abc", true)]
    [InlineData("a?c", "a/c", false)]
    [InlineData("?", "\ud83d\ude00", true)]
    [InlineData("[a-c]x", "bx", true)]
    [InlineData("[^a-c]x", "bx", false)]
    [InlineData("[^a-c]x", "dx", true)]
    [InlineData("a\\*", "a*", true)]
    [InlineData("a\\*", "ab", false)]
    [InlineData("[a", "a", false)]
    [InlineData("[]a]", "a", false)]
    [InlineData("a\\", "a", false)]
    [InlineData("", "", true)]
    [InlineData("", "a", false)]
    public void Glob(string pattern, string name, bool expected) => Assert.Equal(expected, GoGlob.IsMatch(pattern, name));
}