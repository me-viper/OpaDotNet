namespace OpaDotNet.Compilation.Abstractions;

/// <summary>
/// Compilation extensions.
/// </summary>
[PublicAPI]
public static class RegoCompilerExtensions
{
    /// <summary>
    /// Compiles OPA bundle from rego bundle stream.
    /// </summary>
    /// <param name="compiler">Compiler instance.</param>
    /// <param name="sourceFilePath">Source file path.</param>
    /// <param name="parameters">Compiler parameters.</param>
    /// <returns>Compiled OPA bundle stream.</returns>
    public static Task<Stream> CompileFileAsync(
        this IRegoCompiler compiler,
        string sourceFilePath,
        CompilationParameters parameters) => CompileFileAsync(compiler, sourceFilePath, parameters, CancellationToken.None);

    /// <summary>
    /// Compiles OPA bundle from rego bundle stream.
    /// </summary>
    /// <param name="compiler">Compiler instance.</param>
    /// <param name="sourceFilePath">Source file path.</param>
    /// <param name="parameters">Compiler parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Compiled OPA bundle stream.</returns>
    public static async Task<Stream> CompileFileAsync(
        this IRegoCompiler compiler,
        string sourceFilePath,
        CompilationParameters parameters,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(sourceFilePath);
        ArgumentNullException.ThrowIfNull(parameters);

        return await compiler.Compile(
            sourceFilePath,
            parameters,
            cancellationToken
            ).ConfigureAwait(false);
    }

    /// <summary>
    /// Compiles OPA bundle from rego policy source code.
    /// </summary>
    /// <param name="compiler">Compiler instance.</param>
    /// <param name="source">Policy source code.</param>
    /// <param name="parameters">Compiler parameters.</param>
    /// <remarks>This method always compiles contents as bundle.</remarks>
    /// <returns>Compiled OPA bundle stream.</returns>
    public static Task<Stream> CompileSourceAsync(
        this IRegoCompiler compiler,
        string source,
        CompilationParameters parameters) => CompileSourceAsync(compiler, source, parameters, CancellationToken.None);

    /// <summary>
    /// Compiles OPA bundle from rego policy source code.
    /// </summary>
    /// <param name="compiler">Compiler instance.</param>
    /// <param name="source">Policy source code.</param>
    /// <param name="parameters">Compiler parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <remarks>This method always compiles contents as bundle.</remarks>
    /// <returns>Compiled OPA bundle stream.</returns>
    public static async Task<Stream> CompileSourceAsync(
        this IRegoCompiler compiler,
        string source,
        CompilationParameters parameters,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        ArgumentNullException.ThrowIfNull(parameters);

        using var bundle = new MemoryStream();
        var bw = new BundleWriter(bundle);

        await using (bw.ConfigureAwait(false))
        {
            bw.WriteEntry(source, "policy.rego");
        }

        bundle.Seek(0, SeekOrigin.Begin);

        return await compiler.Compile(
            bundle,
            parameters.IsBundle ? parameters : parameters with { IsBundle = true },
            cancellationToken
            ).ConfigureAwait(false);
    }

    /// <summary>
    /// Compiles OPA bundle from path.
    /// </summary>
    /// <param name="compiler">Compiler instance.</param>
    /// <param name="path">Bundle directory or bundle archive path.</param>
    /// <param name="parameters">Compiler parameters.</param>
    /// <remarks>This method always compiles contents as bundle.</remarks>
    /// <returns>Compiled OPA bundle stream.</returns>
    public static Task<Stream> CompileBundleAsync(
        this IRegoCompiler compiler,
        string path,
        CompilationParameters parameters) => CompileBundleAsync(compiler, path, parameters, CancellationToken.None);

    /// <summary>
    /// Compiles OPA bundle from rego bundle stream.
    /// </summary>
    /// <param name="compiler">Compiler instance.</param>
    /// <param name="path">Bundle directory or bundle archive path.</param>
    /// <param name="parameters">Compiler parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <remarks>This method always compiles contents as bundle.</remarks>
    /// <returns>Compiled OPA bundle stream.</returns>
    public static Task<Stream> CompileBundleAsync(
        this IRegoCompiler compiler,
        string path,
        CompilationParameters parameters,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(parameters);

        return compiler.Compile(
            path,
            parameters.IsBundle ? parameters : parameters with { IsBundle = true },
            cancellationToken
            );
    }

    /// <summary>
    /// Compiles OPA bundle from rego bundle stream.
    /// </summary>
    /// <param name="compiler">Compiler instance.</param>
    /// <param name="bundle">Rego bundle stream.</param>
    /// <param name="parameters">Compiler parameters.</param>
    /// <remarks>This method always compiles contents as bundle.</remarks>
    /// <returns>Compiled OPA bundle stream.</returns>
    public static Task<Stream> CompileBundleAsync(
        this IRegoCompiler compiler,
        Stream bundle,
        CompilationParameters parameters) => CompileBundleAsync(compiler, bundle, parameters, CancellationToken.None);

    /// <summary>
    /// Compiles OPA bundle from rego bundle stream.
    /// </summary>
    /// <param name="compiler">Compiler instance.</param>
    /// <param name="bundle">Rego bundle stream.</param>
    /// <param name="parameters">Compiler parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <remarks>This method always compiles contents as bundle.</remarks>
    /// <returns>Compiled OPA bundle stream.</returns>
    public static Task<Stream> CompileBundleAsync(
        this IRegoCompiler compiler,
        Stream bundle,
        CompilationParameters parameters,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bundle);
        ArgumentNullException.ThrowIfNull(parameters);

        return compiler.Compile(
            bundle,
            parameters.IsBundle ? parameters : parameters with { IsBundle = true },
            cancellationToken
            );
    }
}