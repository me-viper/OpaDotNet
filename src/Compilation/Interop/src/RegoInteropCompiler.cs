using System.Runtime.InteropServices;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using OpaDotNet.Compilation.Abstractions;

namespace OpaDotNet.Compilation.Interop;

/// <summary>
/// Compiles OPA bundle with OPA SDK interop wrapper.
/// </summary>
[PublicAPI]
public class RegoInteropCompiler : IRegoCompiler
{
    private readonly ILogger _logger;

    /// <summary>
    /// Creates new instance of <see cref="RegoInteropCompiler"/> class.
    /// </summary>
    /// <param name="logger">Logger instance</param>
    public RegoInteropCompiler(ILogger<RegoInteropCompiler>? logger = null)
    {
        _logger = logger ?? NullLogger<RegoInteropCompiler>.Instance;
    }

    private static string NormalizePath(string path) => path.Replace("\\", "/");

    /// <inheritdoc />
    public Task<RegoCompilerVersion> Version(CancellationToken cancellationToken = default)
    {
        var vp = nint.Zero;

        try
        {
            Interop.OpaGetVersion(out vp);

            if (vp == nint.Zero)
                throw new RegoCompilationException("Failed to get version");

            var v = Marshal.PtrToStructure<Interop.OpaVersion>(vp);

            var result = new RegoCompilerVersion
            {
                Version = v.LibVersion,
                Commit = v.Commit,
                Platform = v.Platform,
                GoVersion = v.GoVersion,
            };

            return Task.FromResult(result);
        }
        finally
        {
            if (vp != nint.Zero)
                Interop.OpaFreeVersion(vp);
        }
    }

    /// <inheritdoc />
    public Task<Stream> Compile(
        string path,
        CompilationParameters parameters,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(parameters);

        if (path.StartsWith("./") || path.StartsWith(".\\"))
            path = path[2..];

        // Native call is blocking and can't be interrupted once started.
        return Task.Run(() => Interop.Compile(NormalizePath(path), parameters, false, _logger), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Stream> Compile(
        Stream stream,
        CompilationParameters parameters,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(parameters);

        using var source = new MemoryStream();
        await stream.CopyToAsync(source, cancellationToken).ConfigureAwait(false);
        source.Seek(0, SeekOrigin.Begin);

        using var bundle = new MemoryStream();

        if (!parameters.IsBundle)
        {
            var bw = new BundleWriter(bundle);

            await using (bw.ConfigureAwait(false))
                bw.WriteEntry(source, "policy.rego");
        }

        var input = parameters.IsBundle ? source : bundle;
        var bytes = input.GetBuffer().AsMemory(0, (int)input.Length);

        // Native call is blocking and can't be interrupted once started.
        return await Task.Run(() => Interop.Compile(bytes, parameters, true, _logger), cancellationToken).ConfigureAwait(false);
    }
}