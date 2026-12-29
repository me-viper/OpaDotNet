using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.FileProviders.Physical;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

using OpaDotNet.Extensions.AspNetCore.Telemetry;

namespace OpaDotNet.Extensions.AspNetCore;

/// <summary>
/// Loads already compiled policy bundle from <see cref="OpaAuthorizationOptions.PolicyBundlePath"/>. Reloads it on changes if
/// <see cref="OpaAuthorizationOptions.MonitoringInterval"/> is set.
/// </summary>
[PublicAPI]
public sealed class CompiledBundlePolicySource : PathPolicySource
{
    private readonly PhysicalFileProvider? _fileProvider;

    /// <summary>
    /// Creates new instance of <see cref="CompiledBundlePolicySource"/>.
    /// </summary>
    /// <param name="options">OPA authorization options.</param>
    /// <param name="evaluatorFactory">Factory which creates evaluators for the current policy bundle.</param>
    /// <param name="loggerFactory">Logger factory.</param>
    /// <exception cref="FileNotFoundException">Policy bundle file doesn't exist.</exception>
    public CompiledBundlePolicySource(
        IOptionsMonitor<OpaAuthorizationOptions> options,
        IMutableOpaEvaluatorFactory evaluatorFactory,
        ILoggerFactory loggerFactory) : base(options, evaluatorFactory, loggerFactory)
    {
        var path = Options.PolicyBundlePath!;

        if (!Path.IsPathRooted(Options.PolicyBundlePath!))
            path = Path.GetFullPath(Options.PolicyBundlePath!);

        if (!File.Exists(path))
            throw new FileNotFoundException("Policy bundle file was not found", path);

        if (MonitoringEnabled)
        {
            _fileProvider = new PhysicalFileProvider(
                Path.GetDirectoryName(path)!,
                ExclusionFilters.Sensitive
                );

            var file = Path.GetFileName(path);

            CompositeChangeToken MakePolicyChangeToken() => new([_fileProvider.Watch(file)]);

            void OnPolicyChange()
            {
                Logger.BundleCompilationHasChanges();
                NeedsRecompilation = true;
            }

            PolicyWatcher = ChangeToken.OnChange(MakePolicyChangeToken, OnPolicyChange);
        }
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _fileProvider?.Dispose();

        base.Dispose(disposing);
    }

    /// <inheritdoc />
    protected override Task<Stream?> CompileBundleFromSource(bool recompiling, CancellationToken cancellationToken = default)
    {
        var stream = new FileStream(Options.PolicyBundlePath!, FileMode.Open, FileAccess.Read);
        return Task.FromResult<Stream?>(stream);
    }
}