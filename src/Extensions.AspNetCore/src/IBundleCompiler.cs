using OpaDotNet.Compilation.Abstractions;

namespace OpaDotNet.Extensions.AspNetCore;

/// <summary>
/// Compiles policy bundles with parameters from <see cref="OpaAuthorizationOptions.Compiler"/> and registered
/// capabilities providers.
/// </summary>
[PublicAPI]
public interface IBundleCompiler
{
    /// <summary>
    /// Underlying Rego compiler.
    /// </summary>
    IRegoCompiler Compiler { get; }

    /// <summary>
    /// Compiler configuration.
    /// </summary>
    RegoCompilerOptions CompilerOptions { get; }

    /// <summary>
    /// Compiles policy bundle from the file system.
    /// </summary>
    /// <param name="source">Path to the policy sources.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Compiled bundle, or <c>null</c> if the compiler produced none.</returns>
    Task<Stream?> Compile(string source, CancellationToken cancellationToken);

    /// <summary>
    /// Compiles policy bundle from the file system.
    /// </summary>
    /// <param name="source">Path to the policy sources.</param>
    /// <param name="configureCompiler">Changes compilation parameters built from <see cref="CompilerOptions"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Compiled bundle, or <c>null</c> if the compiler produced none.</returns>
    Task<Stream?> Compile(
        string source,
        Action<CompilationParameters> configureCompiler,
        CancellationToken cancellationToken);

    /// <summary>
    /// Compiles policy bundle from the stream.
    /// </summary>
    /// <param name="source">Policy sources.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Compiled bundle, or <c>null</c> if the compiler produced none.</returns>
    Task<Stream?> Compile(Stream source, CancellationToken cancellationToken);

    /// <summary>
    /// Compiles policy bundle from the stream.
    /// </summary>
    /// <param name="source">Policy sources.</param>
    /// <param name="configureCompiler">Changes compilation parameters built from <see cref="CompilerOptions"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Compiled bundle, or <c>null</c> if the compiler produced none.</returns>
    Task<Stream?> Compile(
        Stream source,
        Action<CompilationParameters> configureCompiler,
        CancellationToken cancellationToken
        );
}