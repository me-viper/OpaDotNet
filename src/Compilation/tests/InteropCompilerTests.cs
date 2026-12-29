using System.Formats.Tar;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

using Microsoft.Extensions.Logging;

using OpaDotNet.Compilation.Abstractions;
using OpaDotNet.Compilation.Interop;
using OpaDotNet.Compilation.Tests.Common;
using OpaDotNet.InternalTesting;

namespace OpaDotNet.Compilation.Tests;

[UsedImplicitly]
[Trait(Utils.CompilerTrait, Utils.InteropCompilerTrait)]
public class InteropCompilerTests(ITestOutputHelper output) : CompilerTests<RegoInteropCompiler>(output)
{
    static InteropCompilerTests()
    {
        // https://github.com/dotnet/sdk/issues/24708
        NativeLibrary.SetDllImportResolver(
            typeof(RegoInteropCompiler).Assembly,
            DllImportResolver
            );
    }

    protected override string BaseOutputPath => "iop";

    protected override RegoInteropCompiler CreateCompiler(ILoggerFactory? loggerFactory = null)
    {
        return new RegoInteropCompiler(loggerFactory?.CreateLogger<RegoInteropCompiler>());
    }

    private static IntPtr DllImportResolver(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            return NativeLibrary.Load(Path.Combine("runtimes/linux-x64/native", libraryName), assembly, searchPath);

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return NativeLibrary.Load(Path.Combine("runtimes/win-x64/native", libraryName), assembly, searchPath);

        return IntPtr.Zero;
    }

    private const string NonAscii = "\u0442\u0435\u0441\u0442-\u65E5\u672C";

    // Redefines built-in 'upper' to accept numbers.
    private const string UpperCaps = """
        {
          "builtins": [
            {
              "name": "upper",
              "decl": { "args": [{ "type": "number" }], "result": { "type": "string" }, "type": "function" }
            }
          ]
        }
        """;

    private const string UpperPolicy = """
        package example
        allow if upper(1) == "x"
        """;

    private static MemoryStream CreateBundle(params (string Path, string Content)[] files)
    {
        var result = new MemoryStream();

        using (var bw = new BundleWriter(result))
        {
            foreach (var (path, content) in files)
                bw.WriteEntry(content, path);
        }

        result.Seek(0, SeekOrigin.Begin);
        return result;
    }

    private static CompilationParameters BundleParameters() => new()
    {
        IsBundle = true,
        Entrypoints = TestHelpers.SimplePolicyEntrypoints,
    };

    [Fact]
    public async Task CompilerPanic()
    {
        using var bundle = CreateBundle(("policy.rego", TestHelpers.SimplePolicySource));
        var parameters = BundleParameters();
        parameters.CapabilitiesBytes = """{"builtins":[null],"features":["rego_v1"]}"""u8.ToArray();

        var ex = await Assert.ThrowsAsync<RegoCompilationException>(() => CreateCompiler(LoggerFactory).Compile(bundle, parameters, TestContext.Current.CancellationToken)
            );

        Assert.Contains("internal compiler error", ex.Message);
    }

    [Fact]
    public async Task NonAsciiPathAndRevision()
    {
        var dir = Directory.CreateDirectory(Path.Combine(BaseOutputPath, NonAscii));
        var source = Path.Combine(dir.FullName, "policy.rego");
        await File.WriteAllTextAsync(source, TestHelpers.SimplePolicySource, TestContext.Current.CancellationToken);

        var parameters = BundleParameters();
        parameters.Revision = NonAscii;

        await using var policy = await CreateCompiler(LoggerFactory)
            .Compile(dir.FullName, parameters, TestContext.Current.CancellationToken);

        AssertBundle.Content(
            policy,
            p => AssertBundle.HasEntry(p, "/policy.wasm"),
            p => AssertBundle.AssertManifest(p, pp => string.Equals(pp.Revision, NonAscii, StringComparison.Ordinal))
            );
    }

    [Fact]
    public async Task NonAsciiEntrypointAndIgnore()
    {
        var src = $$"""
            package example
            rules["{{NonAscii}}"] := 1
            """;

        using var bundle = CreateBundle(("policy.rego", src), ($"{NonAscii}.rego", "bad rego"));
        var parameters = BundleParameters();
        parameters.Entrypoints = [$"example/rules/{NonAscii}"];
        parameters.Ignore = new HashSet<string> { $"{NonAscii}.rego" };

        await using var policy = await CreateCompiler(LoggerFactory)
            .Compile(bundle, parameters, TestContext.Current.CancellationToken);

        AssertBundle.IsValid(policy);
    }

    [Fact]
    public async Task NonAsciiError()
    {
        using var bundle = CreateBundle(("policy.rego", $"package example\nallow if {NonAscii}(1)"));

        var ex = await Assert.ThrowsAsync<RegoCompilationException>(() => CreateCompiler(LoggerFactory).Compile(bundle, BundleParameters(), TestContext.Current.CancellationToken)
            );

        Assert.Contains(NonAscii, ex.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NonSeekableStream(bool isBundle)
    {
        using var bundle = isBundle
            ? CreateBundle(("policy.rego", TestHelpers.SimplePolicySource))
            : new MemoryStream(Encoding.UTF8.GetBytes(TestHelpers.SimplePolicySource));

        await using var stream = new ChunkedStream(bundle);
        var parameters = BundleParameters();
        parameters.IsBundle = isBundle;

        await using var policy = await CreateCompiler(LoggerFactory)
            .Compile(stream, parameters, TestContext.Current.CancellationToken);

        AssertBundle.IsValid(policy);
    }

    [Fact]
    public async Task StreamIgnore()
    {
        using var bundle = CreateBundle(
            ("policy.rego", TestHelpers.SimplePolicySource),
            ("bad.rego", "bad rego")
            );

        var parameters = BundleParameters();
        parameters.Ignore = new HashSet<string> { "bad.rego" };

        await using var policy = await CreateCompiler(LoggerFactory)
            .Compile(bundle, parameters, TestContext.Current.CancellationToken);

        AssertBundle.IsValid(policy);
    }

    [Fact]
    public async Task StreamCapabilitiesSyntax()
    {
        using var bundle = CreateBundle(("policy.rego", TestHelpers.SimplePolicySource));
        var parameters = BundleParameters();
        parameters.CapabilitiesVersion = "v0.50.0";

        var ex = await Assert.ThrowsAsync<RegoCompilationException>(() => CreateCompiler(LoggerFactory).Compile(bundle, parameters, TestContext.Current.CancellationToken)
            );

        Assert.Contains("rego_v1 feature required", ex.Message);
    }

    [Theory]
    [InlineData(RegoVersion.V0, 0)]
    [InlineData(RegoVersion.V1, 1)]
    public async Task StreamOutputMatchesPath(RegoVersion regoVersion, int manifestVersion)
    {
        using var bundle = CreateBundle(
            ("policy.rego", TestHelpers.SimplePolicySource),
            ("nested/other.rego", TestHelpers.PolicySource("other", "allow")),
            ("nested/data.json", """{"a":1}""")
            );

        Directory.CreateDirectory(BaseOutputPath);
        var path = Path.Combine(BaseOutputPath, $"{Path.GetRandomFileName()}.tar.gz");
        await File.WriteAllBytesAsync(path, bundle.ToArray(), TestContext.Current.CancellationToken);

        var parameters = BundleParameters();
        parameters.RegoVersion = regoVersion;
        var compiler = CreateCompiler(LoggerFactory);

        await using var fromPath = await compiler.Compile(path, parameters, TestContext.Current.CancellationToken);
        await using var fromStream = await compiler.Compile(bundle, parameters, TestContext.Current.CancellationToken);

        var expected = ReadEntries(fromPath);
        var actual = ReadEntries(fromStream);

        Assert.Equal(expected, actual);
        Assert.Contains("/policy.rego", actual.Keys);
        Assert.Contains($"\"rego_version\":{manifestVersion}", actual["/.manifest"]);
    }

    [Fact]
    public async Task CustomCapabilitiesOverrideBuiltin()
    {
        using var bundle = CreateBundle(("policy.rego", UpperPolicy));
        var parameters = BundleParameters();
        parameters.CapabilitiesVersion = DefaultCaps;
        parameters.CapabilitiesBytes = Encoding.UTF8.GetBytes(UpperCaps);

        await using var policy = await CreateCompiler(LoggerFactory)
            .Compile(bundle, parameters, TestContext.Current.CancellationToken);

        AssertBundle.IsValid(policy);
    }

    [Fact]
    public async Task CapabilitiesBytesWithBom()
    {
        using var bundle = CreateBundle(("policy.rego", TestHelpers.SimplePolicySource));
        var parameters = BundleParameters();
        parameters.CapabilitiesVersion = DefaultCaps;
        parameters.CapabilitiesBytes = (byte[])[.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(UpperCaps)];

        await using var policy = await CreateCompiler(LoggerFactory)
            .Compile(bundle, parameters, TestContext.Current.CancellationToken);

        AssertBundle.IsValid(policy);
    }

    [Fact]
    public async Task MissingCapabilitiesFile()
    {
        using var bundle = CreateBundle(("policy.rego", TestHelpers.SimplePolicySource));
        var parameters = BundleParameters();
        parameters.CapabilitiesFilePath = "missing.json";

        var ex = await Assert.ThrowsAsync<RegoCompilationException>(() => CreateCompiler(LoggerFactory).Compile(bundle, parameters, TestContext.Current.CancellationToken)
            );

        Assert.Contains("missing.json", ex.Message);
    }

    [Fact]
    public async Task Cancelled()
    {
        using var bundle = CreateBundle(("policy.rego", TestHelpers.SimplePolicySource));
        var compiler = CreateCompiler(LoggerFactory);
        var cancelled = new CancellationToken(true);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => compiler.Compile(Path.Combine("TestData", "policy.rego"), new CompilationParameters(), cancelled)
            );

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => compiler.Compile(bundle, BundleParameters(), cancelled)
            );
    }

    private static SortedDictionary<string, string> ReadEntries(Stream bundle)
    {
        using var gzip = new GZipStream(bundle, CompressionMode.Decompress);
        using var ms = new MemoryStream();
        gzip.CopyTo(ms);
        ms.Seek(0, SeekOrigin.Begin);

        using var tr = new TarReader(ms);
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);

        while (tr.GetNextEntry() is { } entry)
        {
            using var content = new MemoryStream();
            entry.DataStream?.CopyTo(content);
            result.Add(entry.Name, Encoding.Latin1.GetString(content.ToArray()));
        }

        return result;
    }

    // Non-seekable stream which returns data in small parts.
    private sealed class ChunkedStream(Stream inner) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, Math.Min(count, 7));

        public override void Flush() => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}