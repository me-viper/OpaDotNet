using System.IO.Compression;
using System.Text;

using Microsoft.Extensions.Logging;

using OpaDotNet.Compilation.Abstractions;
using OpaDotNet.Extensions.AspNetCore.Tests.Common;
using OpaDotNet.Wasm;

namespace OpaDotNet.Extensions.AspNetCore.Tests;

public class BundleCompilerTests
{
    private const string Caps = """{ "builtins": [] }""";

    private readonly RecordingCompiler _compiler = new();

    private readonly RecordingLogger _logger = new();

    private BundleCompiler Create(RegoCompilerOptions options, params ICapabilitiesProvider[] providers)
        => new(_compiler, TestOptionsMonitor.Create(new OpaAuthorizationOptions { Compiler = options }), providers, _logger);

    private static string GetCaps(CompilationParameters parameters) => Encoding.UTF8.GetString(parameters.CapabilitiesBytes.Span);

    [Theory]
    [InlineData("1.2.3")]
    [InlineData("v1.2.3")]
    public async Task ProviderWithoutVersionUsesCompilerVersion(string compilerVersion)
    {
        _compiler.OpaVersion = compilerVersion;
        var compiler = Create(new(), new CapsProvider());

        await compiler.Compile("test", TestContext.Current.CancellationToken);
        await compiler.Compile("test", TestContext.Current.CancellationToken);

        Assert.Equal("v1.2.3", _compiler.Parameters!.CapabilitiesVersion);
        Assert.Equal(Caps, GetCaps(_compiler.Parameters));
        Assert.Equal(1, _compiler.VersionCalls);
    }

    [Fact]
    public async Task UnknownCompilerVersion()
    {
        _compiler.OpaVersion = null;
        var compiler = Create(new(), new CapsProvider());

        await Assert.ThrowsAsync<RegoCompilationException>(() => compiler.Compile("test", TestContext.Current.CancellationToken)
            );
    }

    [Fact]
    public async Task ExplicitVersionIsKept()
    {
        var compiler = Create(new() { CapabilitiesVersion = "v0.53.0" }, new CapsProvider());

        await compiler.Compile("test", TestContext.Current.CancellationToken);

        Assert.Equal("v0.53.0", _compiler.Parameters!.CapabilitiesVersion);
        Assert.Equal(0, _compiler.VersionCalls);
    }

    [Fact]
    public async Task NoProviders()
    {
        var compiler = Create(new());

        await compiler.Compile("test", TestContext.Current.CancellationToken);

        Assert.Null(_compiler.Parameters!.CapabilitiesVersion);
        Assert.True(_compiler.Parameters.CapabilitiesBytes.IsEmpty);
        Assert.Equal(0, _compiler.VersionCalls);
    }

    [Fact]
    public async Task CapabilitiesFileIgnoresProviders()
    {
        var path = Path.GetTempFileName();

        try
        {
            const string fileCaps = """{ "builtins": [], "features": [] }""";
            await File.WriteAllTextAsync(path, fileCaps, TestContext.Current.CancellationToken);

            var compiler = Create(new() { CapabilitiesFilePath = path }, new CapsProvider());
            await compiler.Compile("test", TestContext.Current.CancellationToken);

            Assert.Null(_compiler.Parameters!.CapabilitiesVersion);
            Assert.Equal(fileCaps, GetCaps(_compiler.Parameters));
            Assert.Equal(LogLevel.Warning, Assert.Single(_logger.Levels));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // GZipStream is neither seekable nor has length.
    private sealed class CapsProvider : ICapabilitiesProvider
    {
        public Stream GetCapabilities()
        {
            var ms = new MemoryStream();

            using (var gzip = new GZipStream(ms, CompressionMode.Compress, true))
                gzip.Write(Encoding.UTF8.GetBytes(Caps));

            ms.Seek(0, SeekOrigin.Begin);
            return new GZipStream(ms, CompressionMode.Decompress);
        }
    }

    private sealed class RecordingCompiler : IRegoCompiler
    {
        public string? OpaVersion { get; set; } = "1.2.3";

        public int VersionCalls { get; private set; }

        public CompilationParameters? Parameters { get; private set; }

        public Task<RegoCompilerVersion> Version(CancellationToken cancellationToken = default)
        {
            VersionCalls++;
            return Task.FromResult(new RegoCompilerVersion { Version = OpaVersion });
        }

        public Task<Stream> Compile(string path, CompilationParameters parameters, CancellationToken cancellationToken)
        {
            Parameters = parameters;
            return Task.FromResult(Stream.Null);
        }

        public Task<Stream> Compile(Stream stream, CompilationParameters parameters, CancellationToken cancellationToken)
        {
            Parameters = parameters;
            return Task.FromResult(Stream.Null);
        }
    }

    private sealed class RecordingLogger : ILogger<BundleCompiler>
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) => Levels.Add(logLevel);
    }
}