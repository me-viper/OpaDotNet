namespace OpaDotNet.Wasm.Tests.Common;

/// <summary>
/// Unique directory which is deleted on dispose, so tests which run in parallel don't share files.
/// </summary>
internal sealed class TempDirectory : IDisposable
{
    public DirectoryInfo Info { get; } = Directory.CreateTempSubdirectory("opa-tests-");

    public void Dispose() => Info.Delete(true);
}