using DotNext.Threading;

using Microsoft.Extensions.ObjectPool;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

using OpaDotNet.Extensions.AspNetCore.Telemetry;
using OpaDotNet.Wasm;

namespace OpaDotNet.Extensions.AspNetCore;

internal class PooledOpaPolicyService : IOpaPolicyService, IDisposable
{
    private static readonly TimeSpan WriteLockTimeout = TimeSpan.FromSeconds(60);

    private ObjectPool<IOpaEvaluator> _evaluatorPool;

    private readonly ILogger _logger;

    private readonly IDisposable _recompilationMonitor;

    private readonly OpaEvaluatorPoolProvider _poolProvider;

    private readonly IOpaPolicySource _factoryProvider;

    // Locks are intentionally never disposed: evaluations can still hold or wait for them when the service is disposed.
    private readonly AsyncReaderWriterLock _syncLock = new();

    private readonly SemaphoreSlim? _concurrencyLock;

    private volatile bool _disposed;

    public PooledOpaPolicyService(
        IOpaPolicySource factoryProvider,
        IOptions<OpaAuthorizationOptions> options,
        OpaEvaluatorPoolProvider poolProvider,
        ILogger<PooledOpaPolicyService> logger)
    {
        ArgumentNullException.ThrowIfNull(factoryProvider);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(poolProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _factoryProvider = factoryProvider;
        _poolProvider = poolProvider;
        _logger = logger;

        _poolProvider.MaximumRetained = options.Value.MaximumEvaluatorsRetained;

        if (options.Value.MaximumEvaluators > 0)
            _concurrencyLock = new(options.Value.MaximumEvaluators, options.Value.MaximumEvaluators);

        _evaluatorPool = _poolProvider.Create(new OpaEvaluatorPoolPolicy(() => _factoryProvider.CreateEvaluator()));
        _recompilationMonitor = ChangeToken.OnChange(factoryProvider.OnPolicyUpdated, ResetPool);
    }

    private void ResetPool()
    {
        _logger.EvaluatorPoolResetting();

        var gotLock = _syncLock.TryEnterWriteLock(WriteLockTimeout);

        if (!gotLock)
            throw new TimeoutException($"Failed to enter write lock within {WriteLockTimeout.TotalSeconds} seconds timeout");

        try
        {
            if (_disposed)
                return;

            var oldPool = _evaluatorPool;
            _evaluatorPool = _poolProvider.Create(new OpaEvaluatorPoolPolicy(() => _factoryProvider.CreateEvaluator()));

            if (oldPool is not IDisposable pool)
            {
                _logger.EvaluatorPoolNotDisposable();
                return;
            }

            _logger.EvaluatorPoolDisposing();
            pool.Dispose();
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private async ValueTask<TResult> EvaluateCoreAsync<TState, TResult>(
        TState state,
        Func<IOpaEvaluator, TState, TResult> evaluate,
        CancellationToken cancellationToken)
    {
        // Wait for the free slot before entering read lock, so queued evaluations don't delay the pool reset.
        if (_concurrencyLock != null)
            await _concurrencyLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await _syncLock.EnterReadLockAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                var pool = _evaluatorPool;
                var evaluator = pool.Get();

                try
                {
                    return evaluate(evaluator, state);
                }
                finally
                {
                    pool.Return(evaluator);
                }
            }
            finally
            {
                _syncLock.Release();
            }
        }
        finally
        {
            _concurrencyLock?.Release();
        }
    }

    public ValueTask<bool> EvaluatePredicate<T>(T input, string entrypoint, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(entrypoint);

        return EvaluateCoreAsync(
            (input, entrypoint),
            static (evaluator, state) => evaluator.EvaluatePredicate(state.input, state.entrypoint).Result,
            cancellationToken
            );
    }

    public ValueTask<TOutput> Evaluate<TInput, TOutput>(TInput input, string entrypoint, CancellationToken cancellationToken)
        where TOutput : notnull
    {
        ArgumentException.ThrowIfNullOrEmpty(entrypoint);

        return EvaluateCoreAsync(
            (input, entrypoint),
            static (evaluator, state) => evaluator.Evaluate<TInput, TOutput>(state.input, state.entrypoint).Result,
            cancellationToken
            );
    }

    public ValueTask<string> EvaluateRaw(ReadOnlyMemory<char> inputJson, string entrypoint, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(entrypoint);

        return EvaluateCoreAsync(
            (inputJson, entrypoint),
            static (evaluator, state) => evaluator.EvaluateRaw(state.inputJson.Span, state.entrypoint),
            cancellationToken
            );
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _recompilationMonitor.Dispose();

        // Let running evaluations finish. If some of them are stuck dispose the pool anyway:
        // it only disposes idle evaluators, the rest are disposed when they are returned.
        var gotLock = _syncLock.TryEnterWriteLock(WriteLockTimeout);

        try
        {
            _disposed = true;

            if (_evaluatorPool is IDisposable pool)
                pool.Dispose();
        }
        finally
        {
            if (gotLock)
                _syncLock.Release();
        }
    }
}