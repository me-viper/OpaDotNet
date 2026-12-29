using Microsoft.Extensions.Logging.Abstractions;

using OpaDotNet.Extensions.AspNetCore.Tests.Common;

namespace OpaDotNet.Extensions.AspNetCore.Tests;

public class OpaPolicySourceTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CancelledWaitDoesNotReleaseCompilationLock()
    {
        using var source = new BlockingPolicySource();

        var running = source.CompileBundle(true, TestToken);
        Assert.Equal(1, source.Started);

        using var cts = new CancellationTokenSource();
        var cancelled = source.CompileBundle(true, cts.Token);
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled.WaitAsync(Timeout, TestToken));

        // Lock is still held by the first compilation.
        var queued = source.CompileBundle(true, TestToken);
        Assert.Equal(1, source.Started);

        source.Gate.SetResult();
        await Task.WhenAll(running, queued).WaitAsync(Timeout, TestToken);
        Assert.Equal(2, source.Started);
    }

    private sealed class BlockingPolicySource() : OpaPolicySource(
        TestOptionsMonitor.Create(new OpaAuthorizationOptions()),
#pragma warning disable CA2000
        new MutableOpaEvaluatorFactory(),
#pragma warning restore CA2000
        NullLoggerFactory.Instance
        )
    {
        public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Started { get; private set; }

        protected override async Task<Stream?> CompileBundleFromSource(
            bool recompiling,
            CancellationToken cancellationToken = default)
        {
            Started++;
            await Gate.Task.WaitAsync(cancellationToken);
            return null;
        }
    }
}