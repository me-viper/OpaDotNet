using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

using OpaDotNet.Wasm;
using OpaDotNet.Wasm.Features;

namespace OpaDotNet.Extensions.AspNetCore.Tests;

public class PooledOpaPolicyServiceTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    private static PooledOpaPolicyService CreateService(IOpaPolicySource source) => new(
        source,
        Options.Create(new OpaAuthorizationOptions { MaximumEvaluators = 1 }),
        new OpaEvaluatorPoolProvider(),
        NullLogger<PooledOpaPolicyService>.Instance
        );

    private static Task<string> StartEvaluationAsync(PooledOpaPolicyService service, CancellationToken cancellationToken)
        => Task.Run(async () => await service.EvaluateRaw("{}".AsMemory(), "ep", cancellationToken), TestToken);

    private static async Task AssertResetWorksAsync(PooledOpaPolicyService service, TestPolicySource source)
    {
        source.Version++;
        await Task.Run(source.NotifyUpdated, TestToken).WaitAsync(Timeout, TestToken);

        var result = await StartEvaluationAsync(service, TestToken).WaitAsync(Timeout, TestToken);
        Assert.Equal($"{source.Version}", result);
    }

    [Fact]
    public async Task CancelledWaitDoesNotLeakLocks()
    {
        using var source = new TestPolicySource();
        using var service = CreateService(source);

        source.Gate.Reset();
        var running = StartEvaluationAsync(service, TestToken);
        Assert.True(source.Started.Wait(Timeout, TestToken));

        using var cts = new CancellationTokenSource();
        var queued = service.EvaluateRaw("{}".AsMemory(), "ep", cts.Token).AsTask();
        Assert.False(queued.IsCompleted);

        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued.WaitAsync(Timeout, TestToken));

        source.Gate.Set();
        Assert.Equal("0", await running.WaitAsync(Timeout, TestToken));

        await AssertResetWorksAsync(service, source);
    }

    [Fact]
    public async Task FailedEvaluatorCreationDoesNotLeakLocks()
    {
        using var source = new TestPolicySource();
        using var service = CreateService(source);

        source.FailCreate = true;

        for (var i = 0; i < 2; i++)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => StartEvaluationAsync(service, TestToken).WaitAsync(Timeout, TestToken)
                );
        }

        source.FailCreate = false;

        await AssertResetWorksAsync(service, source);
    }

    [Fact]
    public async Task QueuedEvaluationDoesNotDelayReset()
    {
        using var source = new TestPolicySource();
        using var service = CreateService(source);

        source.Gate.Reset();
        var running = StartEvaluationAsync(service, TestToken);
        Assert.True(source.Started.Wait(Timeout, TestToken));

        var queued = service.EvaluateRaw("{}".AsMemory(), "ep", TestToken).AsTask();

        source.Version++;
        var reset = Task.Run(source.NotifyUpdated, TestToken);

        // Let reset start waiting for the write lock.
        await Task.Delay(500, TestToken);
        source.Gate.Set();

        await reset.WaitAsync(Timeout, TestToken);
        Assert.Equal("0", await running.WaitAsync(Timeout, TestToken));
        Assert.Equal("1", await queued.WaitAsync(Timeout, TestToken));
    }

    [Fact]
    public async Task DisposeWaitsForRunningEvaluation()
    {
        using var source = new TestPolicySource();
        using var service = CreateService(source);

        source.Gate.Reset();
        var running = StartEvaluationAsync(service, TestToken);
        Assert.True(source.Started.Wait(Timeout, TestToken));

        var queued = service.EvaluateRaw("{}".AsMemory(), "ep", TestToken).AsTask();
        var dispose = Task.Run(service.Dispose, TestToken);

        // Let dispose start waiting for the write lock.
        await Task.Delay(500, TestToken);
        Assert.False(dispose.IsCompleted);
        source.Gate.Set();

        await dispose.WaitAsync(Timeout, TestToken);
        Assert.Equal("0", await running.WaitAsync(Timeout, TestToken));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => queued.WaitAsync(Timeout, TestToken));
        Assert.Equal(source.Created, source.Disposed);
    }

    private sealed class TestPolicySource : IOpaPolicySource
    {
        private CancellationTokenSource _changeTokenSource = new();

        public ManualResetEventSlim Gate { get; } = new(true);

        public ManualResetEventSlim Started { get; } = new();

        public bool FailCreate { get; set; }

        public int Version { get; set; }

        public int Created { get; private set; }

        public int Disposed { get; private set; }

        public IOpaEvaluator CreateEvaluator()
        {
            if (FailCreate)
                throw new InvalidOperationException("Failed to create evaluator");

            Created++;
            return new TestEvaluator(this, $"{Version}");
        }

        public IChangeToken OnPolicyUpdated() => new CancellationChangeToken(_changeTokenSource.Token);

        public void NotifyUpdated()
        {
            using var old = _changeTokenSource;
            _changeTokenSource = new();
            old.Cancel();
        }

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public void Dispose()
        {
            _changeTokenSource.Dispose();
            Gate.Dispose();
            Started.Dispose();
        }

        private sealed class TestEvaluator(TestPolicySource source, string version) : IOpaEvaluator
        {
            public Version AbiVersion { get; } = new(1, 3);

            public string EvaluateRaw(ReadOnlySpan<char> inputJson, string? entrypoint = null)
            {
                source.Started.Set();
                Assert.True(source.Gate.Wait(Timeout));
                return version;
            }

            public void Dispose() => source.Disposed++;

            public PolicyEvaluationResult<bool> EvaluatePredicate<TInput>(TInput input, string? entrypoint = null)
                => throw new NotSupportedException();

            public PolicyEvaluationResult<TOutput> Evaluate<TInput, TOutput>(TInput input, string? entrypoint = null)
                where TOutput : notnull => throw new NotSupportedException();

            public PolicyEvaluationResult<TOutput?> EvaluateOrDefault<TInput, TOutput>(TInput input, string? entrypoint = null)
                => throw new NotSupportedException();

            public void SetDataFromRawJson(ReadOnlySpan<char> dataJson) => throw new NotSupportedException();

            public void SetDataFromStream(Stream? utf8Json) => throw new NotSupportedException();

            public void SetData<T>(T? data) where T : class => throw new NotSupportedException();

            public void Reset() => throw new NotSupportedException();

            public bool TryGetFeature<TFeature>([MaybeNullWhen(false)] out TFeature feature)
                where TFeature : class, IOpaEvaluatorFeature => throw new NotSupportedException();
        }
    }
}