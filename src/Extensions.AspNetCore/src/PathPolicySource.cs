using Microsoft.Extensions.Options;

using OpaDotNet.Extensions.AspNetCore.Telemetry;

namespace OpaDotNet.Extensions.AspNetCore;

/// <summary>
/// Base class for policy sources which read policies from <see cref="OpaAuthorizationOptions.PolicyBundlePath"/>.
/// </summary>
public abstract class PathPolicySource : OpaPolicySource
{
    /// <summary>
    /// Subscription to the file changes. Disposed together with the policy source.
    /// </summary>
    protected IDisposable? PolicyWatcher { get; init; }

    private readonly PeriodicTimer? _changesMonitor;

    private readonly CancellationTokenSource _cancellationTokenSource = new();

    /// <summary>
    /// Set to <c>true</c> to recompile policies on the next <see cref="OpaAuthorizationOptions.MonitoringInterval"/> tick.
    /// </summary>
    protected bool NeedsRecompilation { get; set; }

    /// <summary>
    /// <c>true</c> if <see cref="OpaAuthorizationOptions.MonitoringInterval"/> is set; otherwise <c>false</c>.
    /// </summary>
    protected bool MonitoringEnabled => Options.MonitoringInterval > TimeSpan.Zero;

    /// <summary>
    /// Initializes the policy source.
    /// </summary>
    /// <param name="options">OPA authorization options.</param>
    /// <param name="evaluatorFactory">Factory which creates evaluators for the current policy bundle.</param>
    /// <param name="loggerFactory">Logger factory.</param>
    /// <exception cref="InvalidOperationException">
    /// <see cref="OpaAuthorizationOptions.PolicyBundlePath"/> is not specified.
    /// </exception>
    protected PathPolicySource(
        IOptionsMonitor<OpaAuthorizationOptions> options,
        IMutableOpaEvaluatorFactory evaluatorFactory,
        ILoggerFactory loggerFactory) : base(options, evaluatorFactory, loggerFactory)
    {
        if (string.IsNullOrWhiteSpace(Options.PolicyBundlePath))
        {
            throw new InvalidOperationException(
                $"{GetType()} requires OpaAuthorizationOptions.PolicyBundlePath specified"
                );
        }

        if (MonitoringEnabled)
            _changesMonitor = new(Options.MonitoringInterval);
    }

    private async Task TrackPolicyChanged(CancellationToken cancellationToken)
    {
        if (!MonitoringEnabled || _changesMonitor == null)
            return;

        Logger.PolicySourceWatchStarted(Options.PolicyBundlePath!);

        while (await _changesMonitor.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
        {
            try
            {
                if (!NeedsRecompilation)
                    continue;

                if (cancellationToken.IsCancellationRequested)
                    break;

                NeedsRecompilation = false;

                Logger.BundleCompilationHasChanges();
                await CompileBundle(true, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception)
            {
                NeedsRecompilation = true;
            }
        }

        Logger.PolicySourceWatchStopped();
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        try
        {
            if (disposing)
            {
                _changesMonitor?.Dispose();
                PolicyWatcher?.Dispose();
                _cancellationTokenSource.Dispose();
            }
        }
        finally
        {
            base.Dispose(disposing);
        }
    }

    /// <inheritdoc/>
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await base.StartAsync(cancellationToken).ConfigureAwait(false);

        if (MonitoringEnabled)
        {
            _ = Task.Run(() => TrackPolicyChanged(_cancellationTokenSource.Token), cancellationToken);
        }
    }

    /// <inheritdoc/>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);

        await _cancellationTokenSource.CancelAsync().ConfigureAwait(false);

        Logger.ServiceStopped();
    }
}