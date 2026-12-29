using OpaDotNet.Wasm;

namespace OpaDotNet.Extensions.AspNetCore;

internal sealed class MutableOpaEvaluatorFactory : IMutableOpaEvaluatorFactory
{
    // Intentionally never disposed: disposing the lock throws if background recompilation is still using it.
    private readonly ReaderWriterLockSlim _lock = new();

    private OpaBundleEvaluatorFactory? _inner;

    private bool _disposed;

    private OpaBundleEvaluatorFactory Inner
    {
        get => _inner ?? throw new InvalidOperationException("Evaluator factory have not been initialized");
    }

    public void Dispose()
    {
        _lock.EnterWriteLock();

        try
        {
            if (_disposed)
                return;

            _disposed = true;
            _inner?.Dispose();
        }
        finally
        {
            _lock.ExitWriteLock();
        }
    }

    public void UpdatePolicy(Stream source, WasmPolicyEngineOptions options)
    {
        // Unpacking the bundle is slow, so don't block evaluator creation while doing it.
        var updated = new OpaBundleEvaluatorFactory(source, options);

        _lock.EnterWriteLock();

        try
        {
            if (_disposed)
            {
                updated.Dispose();
                throw new ObjectDisposedException(nameof(MutableOpaEvaluatorFactory));
            }

            var old = _inner;
            _inner = updated;

            // Nobody is using old factory while we are holding the write lock.
            old?.Dispose();
        }
        finally
        {
            _lock.ExitWriteLock();
        }
    }

    public IOpaEvaluator Create()
    {
        _lock.EnterReadLock();

        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return Inner.Create();
        }
        finally
        {
            _lock.ExitReadLock();
        }
    }
}