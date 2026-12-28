using Microsoft.Extensions.Options;

using OpaDotNet.Compilation.Abstractions;
using OpaDotNet.Extensions.AspNetCore.Telemetry;
using OpaDotNet.Wasm;

namespace OpaDotNet.Extensions.AspNetCore;

internal sealed class BundleCompiler : IBundleCompiler
{
    private readonly ReadOnlyMemory<byte> _capsCache;

    private readonly bool _mergeWithDefaultCaps;

    private string? _defaultCapsVersion;

    public IRegoCompiler Compiler { get; }

    public RegoCompilerOptions CompilerOptions { get; }

    public BundleCompiler(
        IRegoCompiler compiler,
        IOptionsMonitor<OpaAuthorizationOptions> compilerOptions,
        IEnumerable<ICapabilitiesProvider> capabilitiesProviders,
        ILogger<BundleCompiler>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(compiler);
        ArgumentNullException.ThrowIfNull(compilerOptions);
        ArgumentNullException.ThrowIfNull(capabilitiesProviders);

        CompilerOptions = compilerOptions.CurrentValue.Compiler ?? new();
        Compiler = compiler;

        var capsPath = CompilerOptions.CapabilitiesFilePath;
        var providers = capabilitiesProviders.ToList();

        if (!string.IsNullOrWhiteSpace(capsPath))
        {
            if (providers.Count > 0)
                logger?.CapabilitiesProvidersIgnored(capsPath);

            _capsCache = File.ReadAllBytes(capsPath);
            return;
        }

        _capsCache = ReadCapabilities(providers);
        _mergeWithDefaultCaps = !_capsCache.IsEmpty;
    }

    private static byte[] ReadCapabilities(IReadOnlyList<ICapabilitiesProvider> providers)
    {
        if (providers.Count == 0)
            return [];

        var result = ReadCapabilities(providers[0]);

        foreach (var provider in providers.Skip(1))
        {
            using var current = new MemoryStream(result);
            using var next = new MemoryStream(ReadCapabilities(provider));
            using var merged = BundleWriter.MergeCapabilities(current, next);

            result = ReadToEnd(merged);
        }

        return result;
    }

    private static byte[] ReadCapabilities(ICapabilitiesProvider provider)
    {
        using var stream = provider.GetCapabilities();

        // Providers are allowed to return stream positioned at the end.
        if (stream.CanSeek)
            stream.Seek(0, SeekOrigin.Begin);

        return ReadToEnd(stream);
    }

    private static byte[] ReadToEnd(Stream stream)
    {
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    private CompilationParameters MakeParameters()
    {
        var result = new CompilationParameters
        {
            Entrypoints = CompilerOptions.Entrypoints,
            Debug = CompilerOptions.Debug,
            Ignore = CompilerOptions.Ignore,
            CapabilitiesVersion = CompilerOptions.CapabilitiesVersion,
            FollowSymlinks = CompilerOptions.FollowSymlinks,
            PruneUnused = CompilerOptions.PruneUnused,
            OutputPath = CompilerOptions.OutputPath,
            RegoVersion = CompilerOptions.RegoVersion,
            DisablePrintStatements = CompilerOptions.DisablePrintStatements,
            CapabilitiesBytes = _capsCache,
        };

        return result;
    }

    private async Task<CompilationParameters> MakeParametersAsync(
        Action<CompilationParameters> configureCompiler,
        CancellationToken cancellationToken)
    {
        var result = MakeParameters();
        configureCompiler(result);

        // Providers declare custom built-ins only. Without version, they would replace all standard OPA built-ins.
        if (_mergeWithDefaultCaps
            && string.IsNullOrWhiteSpace(result.CapabilitiesVersion)
            && string.IsNullOrWhiteSpace(result.CapabilitiesFilePath)
            && result.CapabilitiesBytes.Equals(_capsCache))
        {
            _defaultCapsVersion ??= await GetDefaultCapabilitiesVersionAsync(cancellationToken).ConfigureAwait(false);
            result.CapabilitiesVersion = _defaultCapsVersion;
        }

        return result;
    }

    private async Task<string> GetDefaultCapabilitiesVersionAsync(CancellationToken cancellationToken)
    {
        var version = (await Compiler.Version(cancellationToken).ConfigureAwait(false)).Version;

        if (string.IsNullOrWhiteSpace(version))
        {
            throw new RegoCompilationException(
                "Failed to detect OPA version to merge custom capabilities with. "
                + $"Specify {nameof(RegoCompilerOptions)}.{nameof(RegoCompilerOptions.CapabilitiesVersion)}"
                );
        }

        // Compiler reports '1.2.3' but capabilities versions are 'v1.2.3'.
        return version.StartsWith('v') ? version : $"v{version}";
    }

    public Task<Stream?> Compile(string source, CancellationToken cancellationToken) => Compile(source, _ => { }, cancellationToken);

    public async Task<Stream?> Compile(
        string source,
        Action<CompilationParameters> configureCompiler,
        CancellationToken cancellationToken)
    {
        var cp = await MakeParametersAsync(configureCompiler, cancellationToken).ConfigureAwait(false);
        return await Compiler.Compile(source, cp, cancellationToken).ConfigureAwait(false);
    }

    public Task<Stream?> Compile(Stream source, CancellationToken cancellationToken) => Compile(source, _ => { }, cancellationToken);

    public async Task<Stream?> Compile(
        Stream source,
        Action<CompilationParameters> configureCompiler,
        CancellationToken cancellationToken)
    {
        var cp = await MakeParametersAsync(configureCompiler, cancellationToken).ConfigureAwait(false);
        return await Compiler.Compile(source, cp, cancellationToken).ConfigureAwait(false);
    }
}