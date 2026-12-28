namespace OpaDotNet.InternalTesting;

public static class Utils
{
    /// <summary>
    /// Must match the OPA version in <c>src/Compilation/Interop/opa-native/go.mod</c>.
    /// </summary>
    public const string DefaultCapabilities = "v1.23.3";

    public const string CompilerTrait = "Compiler";

    public const string CliCompilerTrait = "Cli";

    public const string InteropCompilerTrait = "Interop";

    public static DirectoryInfo CreateTempDirectory(string basePath)
    {
        var path = Path.GetFileNameWithoutExtension(Path.GetTempFileName());
        return Directory.CreateDirectory(Path.Combine(basePath, path));
    }
}