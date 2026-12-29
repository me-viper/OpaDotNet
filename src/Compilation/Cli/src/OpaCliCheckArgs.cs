using System.Globalization;

using OpaDotNet.Compilation.Abstractions;

namespace OpaDotNet.Compilation.Cli;

internal class OpaCliCheckArgs(CheckParameters parameters)
{
    public required string SourcePath { get; init; }

    public string? CapabilitiesFile { get; init; }

    public override string ToString()
    {
        var result = new CliArguments().Value(SourcePath);

        if (parameters.IsBundle)
            result.Raw("-b");

        if (!string.IsNullOrWhiteSpace(CapabilitiesFile))
            result.Option("--capabilities", CapabilitiesFile);
        else if (!string.IsNullOrWhiteSpace(parameters.CapabilitiesVersion))
            result.Option("--capabilities", parameters.CapabilitiesVersion);

        result.Option("--format", parameters.Format.ToString("G").ToLowerInvariant());

        foreach (var s in parameters.Ignore ?? new HashSet<string>())
            result.Option("--ignore", s);

        if (parameters.MaxErrors.HasValue)
            result.Option("--max-errors", parameters.MaxErrors.Value.ToString(CultureInfo.InvariantCulture));

        // opa runs in a different working directory.
        if (!string.IsNullOrWhiteSpace(parameters.Schema))
            result.Option("--schema", Path.GetFullPath(parameters.Schema));

        if (parameters.Strict)
            result.Raw("--strict");

        switch (parameters.RegoVersion)
        {
            case RegoVersion.V0:
                result.Raw("--v0-compatible");
                break;

            case RegoVersion.V0CompatV1:
                result.Raw("--v0-v1");
                break;
        }

        return result.ToString();
    }
}