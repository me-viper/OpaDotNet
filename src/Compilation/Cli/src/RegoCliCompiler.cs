using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using OpaDotNet.Compilation.Abstractions;

namespace OpaDotNet.Compilation.Cli;

/// <summary>
/// Compiles OPA bundle with opa cli tool.
/// </summary>
[PublicAPI]
public class RegoCliCompiler : IRegoCompiler
{
    private readonly ILogger _logger;

    private readonly RegoCliCompilerOptions _options;

    /// <summary>
    /// Creates new instance of <see cref="RegoCliCompiler"/> class.
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="options">Compilation options</param>
    public RegoCliCompiler(ILogger<RegoCliCompiler>? logger = null, RegoCliCompilerOptions? options = null)
    {
        _options = options ?? new();
        _logger = logger ?? NullLogger<RegoCliCompiler>.Instance;
    }

    private string CliPath => string.IsNullOrWhiteSpace(_options.OpaToolPath)
        ? "opa"
        : _options.OpaToolPath;

    private Task<OpaCliWrapper> CreateCliAsync(CancellationToken cancellationToken)
        => OpaCliWrapper.Create(CliPath, _logger, _options.Timeout, cancellationToken);

    private CompilationArtifacts CreateArtifacts(string? outputPath = null)
        => new(outputPath, _options.PreserveBuildArtifacts, _logger);

    private static string NormalizePath(string path) => path.Replace("\\", "/");

    /// <inheritdoc />
    public async Task<RegoCompilerVersion> Version(CancellationToken cancellationToken = default)
    {
        var cli = await CreateCliAsync(cancellationToken).ConfigureAwait(false);
        return cli.VersionInfo;
    }

    /// <inheritdoc />
    public async Task<Stream> Compile(
        string path,
        CompilationParameters parameters,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(parameters);

        path = NormalizePath(path);

        var sourcePath = Path.IsPathRooted(path)
            ? Path.GetRelativePath(AppContext.BaseDirectory, path)
            : Path.GetFullPath(path);

        using var artifacts = CreateArtifacts(parameters.OutputPath);

        return await CompileAsync(sourcePath, parameters, artifacts, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Stream> Compile(
        Stream stream,
        CompilationParameters parameters,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(parameters);

        using var artifacts = CreateArtifacts(parameters.OutputPath);

        var sourcePath = await WriteSourceBundleAsync(stream, parameters.IsBundle, artifacts, cancellationToken)
            .ConfigureAwait(false);

        return await CompileAsync(
            sourcePath,
            parameters.IsBundle ? parameters : parameters with { IsBundle = true },
            artifacts,
            cancellationToken
            ).ConfigureAwait(false);
    }

    private async Task<Stream> CompileAsync(
        string sourcePath,
        CompilationParameters parameters,
        CompilationArtifacts artifacts,
        CancellationToken cancellationToken)
    {
        using var scope = _logger.BeginScope("Bundle {Path}", sourcePath);

        var cli = await CreateCliAsync(cancellationToken).ConfigureAwait(false);

        var fullPath = Path.GetFullPath(sourcePath, AppContext.BaseDirectory);

        if (!Path.Exists(fullPath))
            throw new FileNotFoundException($"Could not find '{fullPath}'", fullPath);

        var capsOpts = new CapabilitiesOptions
        {
            CapabilitiesFilePath = parameters.CapabilitiesFilePath,
            CapabilitiesBytes = parameters.CapabilitiesBytes,
            CapabilitiesVersion = parameters.CapabilitiesVersion,
        };

        var capsFile = await WriteCapabilitiesAsync(cli, capsOpts, artifacts, cancellationToken).ConfigureAwait(false);

        if (parameters.RegoVersion == RegoVersion.V0CompatV1)
            await EnsureV0CompatV1Async(cli, sourcePath, capsFile, parameters, cancellationToken).ConfigureAwait(false);

        var args = new OpaCliBuildArgs
        {
            IsBundle = parameters.IsBundle,
            SourcePath = sourcePath,
            OutputFile = artifacts.NewFile(".tar.gz"),
            Entrypoints = parameters.Entrypoints?.ToHashSet(),
            ExtraArguments = _options.ExtraArguments,
            CapabilitiesFile = capsFile,
            CapabilitiesVersion = parameters.CapabilitiesVersion,
            PruneUnused = parameters.PruneUnused,
            Debug = parameters.Debug,
            Ignore = parameters.Ignore,
            Revision = parameters.Revision,
            RegoVersion = parameters.RegoVersion,
            FollowSymlinks = parameters.FollowSymlinks,
            DisablePrintStatements = parameters.DisablePrintStatements,
        };

        return await BuildAsync(cli, args, cancellationToken).ConfigureAwait(false);
    }

    private static async Task EnsureV0CompatV1Async(
        OpaCliWrapper cli,
        string sourcePath,
        string? capabilitiesFile,
        CompilationParameters parameters,
        CancellationToken cancellationToken)
    {
        var checkParameters = new CheckParameters
        {
            IsBundle = parameters.IsBundle,
            CapabilitiesVersion = parameters.CapabilitiesVersion,
            Ignore = parameters.Ignore,
            RegoVersion = RegoVersion.V0CompatV1,
        };

        var args = new OpaCliCheckArgs(checkParameters)
        {
            SourcePath = sourcePath,
            CapabilitiesFile = capabilitiesFile,
        };

        var result = await cli.Check(args, cancellationToken).ConfigureAwait(false);

        if (!result.Success)
        {
            throw new RegoCompilationException(
                sourcePath,
                $"Policy is not compatible with both Rego v0 and v1.\nOutput: {result.Output}"
                );
        }
    }

    /// <summary>
    /// Check Rego sources for parse and compilation errors.
    /// </summary>
    /// <param name="path">Source file or bundle path.</param>
    /// <param name="parameters">Compiler parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Result of parsing and compiling the source file.</returns>
    public async Task<CheckResult> CheckAsync(
        string path,
        CheckParameters parameters,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(parameters);

        using var artifacts = CreateArtifacts();

        return await CheckAsync(
            Path.GetFullPath(NormalizePath(path)),
            parameters,
            artifacts,
            cancellationToken
            ).ConfigureAwait(false);
    }

    /// <summary>
    /// Check Rego sources for parse and compilation errors.
    /// </summary>
    /// <param name="stream">Source file or bundle stream.</param>
    /// <param name="parameters">Compiler parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Result of parsing and compiling the source file.</returns>
    public async Task<CheckResult> CheckAsync(
        Stream stream,
        CheckParameters parameters,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(parameters);

        using var artifacts = CreateArtifacts();

        var sourcePath = await WriteSourceBundleAsync(stream, parameters.IsBundle, artifacts, cancellationToken)
            .ConfigureAwait(false);

        return await CheckAsync(
            sourcePath,
            parameters.IsBundle ? parameters : parameters with { IsBundle = true },
            artifacts,
            cancellationToken
            ).ConfigureAwait(false);
    }

    private async Task<CheckResult> CheckAsync(
        string sourcePath,
        CheckParameters parameters,
        CompilationArtifacts artifacts,
        CancellationToken cancellationToken)
    {
        using var scope = _logger.BeginScope("Bundle {Path}", sourcePath);

        var cli = await CreateCliAsync(cancellationToken).ConfigureAwait(false);

        var capsOpts = new CapabilitiesOptions
        {
            CapabilitiesFilePath = parameters.CapabilitiesFilePath,
            CapabilitiesBytes = parameters.CapabilitiesBytes,
            CapabilitiesVersion = parameters.CapabilitiesVersion,
        };

        var args = new OpaCliCheckArgs(parameters)
        {
            SourcePath = sourcePath,
            CapabilitiesFile = await WriteCapabilitiesAsync(cli, capsOpts, artifacts, cancellationToken).ConfigureAwait(false),
        };

        return await cli.Check(args, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes stream contents as a bundle archive. Policy source code is wrapped into a bundle.
    /// </summary>
    private static async Task<string> WriteSourceBundleAsync(
        Stream stream,
        bool isBundle,
        CompilationArtifacts artifacts,
        CancellationToken cancellationToken)
    {
        using var source = new MemoryStream();
        await stream.CopyToAsync(source, cancellationToken).ConfigureAwait(false);
        source.Seek(0, SeekOrigin.Begin);

        var result = artifacts.NewFile(".tar.gz");
        var fs = new FileStream(result, FileMode.CreateNew);
        await using var _ = fs.ConfigureAwait(false);

        if (isBundle || IsGZip(source))
        {
            await source.CopyToAsync(fs, cancellationToken).ConfigureAwait(false);
            return result;
        }

        var bw = new BundleWriter(fs);

        await using (bw.ConfigureAwait(false))
            bw.WriteEntry(source, "policy.rego");

        return result;
    }

    private static bool IsGZip(MemoryStream stream)
        => stream.GetBuffer().AsSpan(0, (int)stream.Length).StartsWith((ReadOnlySpan<byte>)[0x1f, 0x8b]);

    private static async Task<string?> WriteCapabilitiesAsync(
        OpaCliWrapper cli,
        CapabilitiesOptions parameters,
        CompilationArtifacts artifacts,
        CancellationToken cancellationToken)
    {
        var hasVersion = !string.IsNullOrWhiteSpace(parameters.CapabilitiesVersion);
        var capabilities = parameters.CapabilitiesBytes;

        if (!string.IsNullOrWhiteSpace(parameters.CapabilitiesFilePath))
        {
            var file = new FileInfo(parameters.CapabilitiesFilePath);

            if (!file.Exists)
                throw new RegoCompilationException($"Capabilities file {file.FullName} was not found");

            if (!hasVersion)
                return file.FullName;

            capabilities = await File.ReadAllBytesAsync(file.FullName, cancellationToken).ConfigureAwait(false);
        }
        else if (capabilities.IsEmpty)
            return null;

        var result = artifacts.NewFile(".json");

        if (!hasVersion)
        {
            await File.WriteAllBytesAsync(result, capabilities, cancellationToken).ConfigureAwait(false);
            return result;
        }

        await cli.Capabilities(result, parameters.CapabilitiesVersion!, cancellationToken).ConfigureAwait(false);
        await MergeCapabilitiesAsync(result, capabilities, cancellationToken).ConfigureAwait(false);

        return result;
    }

    private static async Task MergeCapabilitiesAsync(
        string targetFile,
        ReadOnlyMemory<byte> capabilities,
        CancellationToken cancellationToken)
    {
        try
        {
            using var defaultCaps = new MemoryStream(
                await File.ReadAllBytesAsync(targetFile, cancellationToken).ConfigureAwait(false)
                );

            using var caps = new MemoryStream(capabilities.ToArray());

            var merged = BundleWriter.MergeCapabilities(defaultCaps, caps);
            await using var _ = merged.ConfigureAwait(false);

            var fs = new FileStream(targetFile, FileMode.Create);
            await using var __ = fs.ConfigureAwait(false);

            await merged.CopyToAsync(fs, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new RegoCompilationException(
                targetFile,
                "Failed to parse capabilities",
                ex
                );
        }
    }

    private async Task<Stream> BuildAsync(
        OpaCliWrapper cli,
        OpaCliBuildArgs args,
        CancellationToken cancellationToken)
    {
        await cli.Build(args, cancellationToken).ConfigureAwait(false);

        if (!File.Exists(args.OutputFile))
        {
            throw new RegoCompilationException(
                args.SourcePath,
                $"Failed to locate expected output file {args.OutputFile}"
                );
        }

        _logger.LogInformation("Compilation succeeded");

        if (_options.PreserveBuildArtifacts)
            return new FileStream(args.OutputFile, FileMode.Open, FileAccess.Read);

        // Result must not depend on artifacts, they are removed before it's returned.
        var bytes = await File.ReadAllBytesAsync(args.OutputFile, cancellationToken).ConfigureAwait(false);
        return new MemoryStream(bytes, false);
    }
}