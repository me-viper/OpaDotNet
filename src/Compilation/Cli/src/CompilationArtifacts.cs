using Microsoft.Extensions.Logging;

namespace OpaDotNet.Compilation.Cli;

/// <summary>
/// Owns intermediate files of a single compiler call and removes them when disposed.
/// </summary>
/// <remarks>
/// Files are never placed next to policy sources by default, otherwise opa could load them as policy data.
/// </remarks>
internal sealed class CompilationArtifacts(string? outputPath, bool preserve, ILogger logger) : IDisposable
{
    private readonly List<string> _files = [];

    private DirectoryInfo? _tempDirectory;

    public string NewFile(string extension)
    {
        var directory = string.IsNullOrWhiteSpace(outputPath)
            ? (_tempDirectory ??= Directory.CreateTempSubdirectory("opa-dotnet-")).FullName
            : Path.GetFullPath(outputPath);

        var result = Path.Combine(directory, $"{Guid.NewGuid()}{extension}");
        _files.Add(result);

        if (preserve)
            logger.LogDebug("Build artifact {Path} will be preserved", result);

        return result;
    }

    public void Dispose()
    {
        if (preserve)
            return;

        foreach (var file in _files)
            Delete(() => File.Delete(file));

        if (_tempDirectory != null)
            Delete(() => _tempDirectory.Delete(true));
    }

    private void Delete(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Failed to remove build artifacts");
        }
    }
}