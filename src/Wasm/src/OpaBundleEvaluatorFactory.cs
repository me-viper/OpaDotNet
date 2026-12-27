using OpaDotNet.Wasm.Internal;

namespace OpaDotNet.Wasm;

/// <summary>
/// A factory abstraction for a component that can create <see cref="IOpaEvaluator"/> instances from OPA policy bundle.
/// </summary>
[PublicAPI]
public sealed class OpaBundleEvaluatorFactory : IOpaEvaluatorFactory
{
    private readonly Func<IOpaEvaluator> _factory;

    private readonly Action _disposer;

    private bool _disposed;

    /// <summary>
    /// Creates new instance of <see cref="OpaBundleEvaluatorFactory"/>.
    /// </summary>
    /// <param name="source">OPA policy bundle stream</param>
    public OpaBundleEvaluatorFactory(Stream source) : this(source, WasmPolicyEngineOptions.Default)
    {
    }

    /// <summary>
    /// Creates new instance of <see cref="OpaBundleEvaluatorFactory"/>.
    /// </summary>
    /// <param name="source">OPA policy bundle stream</param>
    /// <param name="options">Evaluation engine options</param>
    public OpaBundleEvaluatorFactory(Stream source, WasmPolicyEngineOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        (_factory, _disposer) = string.IsNullOrWhiteSpace(options.CachePath)
            ? InMemoryFactory(source, options)
            : StreamFactory(source, options);
    }

    private static (Func<IOpaEvaluator>, Action) InMemoryFactory(Stream bundleStream, WasmPolicyEngineOptions options)
    {
        var policy = UnpackBundle(bundleStream, options);
        return (() => OpaEvaluatorFactory.Create(policy.Policy.Span, policy.Data.Span, options), () => { });
    }

    private static (Func<IOpaEvaluator>, Action) StreamFactory(Stream bundleStream, WasmPolicyEngineOptions options)
    {
        DirectoryInfo? cache = null;

        try
        {
            var di = new DirectoryInfo(options.CachePath!);

            if (!di.Exists)
                throw new DirectoryNotFoundException($"Directory {di.FullName} was not found");

            cache = new DirectoryInfo(Path.Combine(di.FullName, Guid.NewGuid().ToString()));
            cache.Create();

            var policyFilePath = Path.Combine(cache.FullName, "bundle.tar.gz");

            using (var fs = new FileStream(policyFilePath, FileMode.CreateNew))
                bundleStream.CopyTo(fs);

            // Report invalid bundles right away. File can be changed later, so it's validated every time it's read.
            _ = ReadPolicy();

            OpaPolicy ReadPolicy()
            {
                using var policyFs = File.OpenRead(policyFilePath);
                return UnpackBundle(policyFs, options);
            }

            IOpaEvaluator Factory()
            {
                var policy = ReadPolicy();
                return OpaEvaluatorFactory.Create(policy.Policy.Span, policy.Data.Span, options);
            }

            var cachePath = cache.FullName;
            void Disposer() => Directory.Delete(cachePath, true);

            return (Factory, Disposer);
        }
        catch (Exception ex)
        {
            if (cache is { Exists: true })
                cache.Delete(true);

            if (ex is OpaRuntimeException)
                throw;

            throw new OpaRuntimeException("Failed to unpack policy bundle", ex);
        }
    }

    private static OpaPolicy UnpackBundle(Stream policyBundle, WasmPolicyEngineOptions options)
    {
        try
        {
            var policy = TarGzHelper.ReadBundleAndValidate(policyBundle, options.SignatureValidation);

            if (policy == null)
                throw new OpaRuntimeException("Failed to unpack policy bundle");

            return policy;
        }
        catch (OpaRuntimeException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new OpaRuntimeException("Failed to unpack policy bundle", ex);
        }
    }

    /// <summary>
    /// Creates new OPA evaluator instance
    /// </summary>
    /// <param name="source">OPA policy WASM binary stream</param>
    /// <param name="options">Evaluation engine options</param>
    /// <returns>New OPA evaluator instance</returns>
    public static IOpaEvaluator Create(Stream source, WasmPolicyEngineOptions? options = null)
    {
        using var result = new OpaBundleEvaluatorFactory(source, options ?? WasmPolicyEngineOptions.Default);
        return result.Create();
    }

    /// <inheritdoc />
    public IOpaEvaluator Create()
    {
        ThrowIfDisposed();
        return _factory();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposer();
        _disposed = true;
    }

    /// <summary>
    /// Throws exception if this instance have been disposed.
    /// </summary>
    /// <exception cref="ObjectDisposedException"></exception>
    [ExcludeFromCodeCoverage]
    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(GetType().ToString());
    }
}