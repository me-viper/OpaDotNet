using System.Runtime.CompilerServices;

using OpaDotNet.Wasm.Internal;

namespace OpaDotNet.Wasm.Tests.Common;

/// <summary>
/// Almost every test compiles its own policy, and most of the CPU time goes to wasmtime compiling it to native code.
/// </summary>
internal static class WasmtimeSetup
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        // Shared by all target frameworks. Wasmtime limits the size of the cache itself.
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "wasmtime-cache"));
        Directory.CreateDirectory(root);

        // Test processes for different target frameworks can run at the same time, so each one has its own config file.
        var configPath = Path.Combine(root, $"config-{Environment.Version.Major}.toml");
        var config = $"[cache]\ndirectory = {JsonSerializer.Serialize(Path.Combine(root, "modules"))}\n";

        if (!File.Exists(configPath) || File.ReadAllText(configPath) != config)
            File.WriteAllText(configPath, config);

        // Tests already run in parallel: compiling each module on all cores only adds overhead.
        OpaEvaluatorFactory.ConfigureEngine = p => p.WithParallelCompilation(false).WithCacheConfig(configPath);
    }
}