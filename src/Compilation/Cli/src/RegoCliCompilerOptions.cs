namespace OpaDotNet.Compilation.Cli;

/// <summary>
/// Contains members that affect compiler behaviour.
/// </summary>
[PublicAPI]
public class RegoCliCompilerOptions
{
    /// <summary>
    /// Full path to opa cli tool.
    /// </summary>
    public string? OpaToolPath { get; set; }

    /// <summary>
    /// Extra arguments to pass to <c>opa build</c> cli tool.
    /// </summary>
    public string? ExtraArguments { get; set; }

    /// <summary>
    /// If <c>true</c> compiler will preserve intermediate compilation artifacts; otherwise they will be deleted.
    /// </summary>
    /// <remarks>
    /// Artifacts are stored in <see cref="Abstractions.CompilationParameters.OutputPath"/> or,
    /// if it's not specified, in a new subdirectory of the system temporary directory.
    /// </remarks>
    public bool PreserveBuildArtifacts { get; set; }

    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Maximum time single opa cli command is allowed to run. Default is 60 seconds.
    /// </summary>
    /// <remarks>
    /// Set to <see cref="System.Threading.Timeout.InfiniteTimeSpan"/> to disable timeout.
    /// </remarks>
    public TimeSpan Timeout { get; set; } = DefaultTimeout;
}