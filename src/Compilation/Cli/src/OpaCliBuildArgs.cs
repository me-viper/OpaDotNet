using System.Globalization;

using OpaDotNet.Compilation.Abstractions;

namespace OpaDotNet.Compilation.Cli;

[PublicAPI]
internal class OpaCliBuildArgs
{
    private static string Type => "wasm";

    public required string OutputFile { get; init; }

    public required string SourcePath { get; init; }

    public bool IsBundle { get; init; }

    public string? CapabilitiesFile { get; init; }

    public string? CapabilitiesVersion { get; init; }

    public IReadOnlySet<string>? Entrypoints { get; init; }

    public int OptimizationLevel { get; init; }

    public bool PruneUnused { get; init; }

    public string? ExtraArguments { get; init; }

    public bool Debug { get; init; }

    public IReadOnlySet<string>? Ignore { get; init; }

    public string? Revision { get; init; }

    public RegoVersion RegoVersion { get; init; }

    public bool FollowSymlinks { get; init; }

    public bool DisablePrintStatements { get; init; }

    public override string ToString()
    {
        var result = new CliArguments().Option("-t", Type);

        if (IsBundle)
            result.Raw("-b");

        foreach (var entrypoint in Entrypoints ?? new HashSet<string>())
            result.Option("-e", entrypoint);

        if (!string.IsNullOrWhiteSpace(CapabilitiesFile))
            result.Option("--capabilities", CapabilitiesFile);
        else if (!string.IsNullOrWhiteSpace(CapabilitiesVersion))
            result.Option("--capabilities", CapabilitiesVersion);

        result.Option("--optimize", OptimizationLevel.ToString(CultureInfo.InvariantCulture));

        if (PruneUnused)
            result.Raw("--prune-unused");

        if (Debug)
            result.Raw("--debug");

        if (!DisablePrintStatements)
            result.Raw("--wasm-include-print");

        // opa build has no counterpart of 'opa check --v0-v1', compiler checks V0CompatV1 policies separately.
        if (RegoVersion != RegoVersion.V1)
            result.Raw("--v0-compatible");

        if (!string.IsNullOrWhiteSpace(Revision))
            result.Option("--revision", Revision);

        if (FollowSymlinks)
            result.Raw("--follow-symlinks");

        foreach (var s in Ignore ?? new HashSet<string>())
            result.Option("--ignore", s);

        result.Option("-o", OutputFile);

        if (!string.IsNullOrWhiteSpace(ExtraArguments))
            result.Raw(ExtraArguments);

        return result.Value(SourcePath).ToString();
    }
}