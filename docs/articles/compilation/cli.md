# OpaDotNet Cli Compiler

Cli compiler is simple wrapper over `opa` CLI tool.

> [!IMPORTANT]
> Internally `RegoCliCompiler` uses `opa` CLI so you need to ensure it is in your `PATH` environment variable or you provided full path in [RegoCliCompilerOptions.OpaToolPath](xref:OpaDotNet.Compilation.Cli.RegoCliCompilerOptions#OpaDotNet_Compilation_Cli_RegoCliCompilerOptions_OpaToolPath).

> [!NOTE]
> `RegoCliCompiler` requires write access to the file system to store intermediate artifacts and outputs. By default it uses a new subdirectory of the system temporary directory. You can override artifacts directory with [CompilationParameters.OutputPath](xref:OpaDotNet.Compilation.Abstractions.CompilationParameters#OpaDotNet_Compilation_Abstractions_CompilationParameters_OutputPath) property. Don't place it inside the directory with policy sources, because `opa` can load artifacts as policy data.

## Add usings

[!code-csharp[](~/snippets/Snippets.cs#CompilationCliUsings)]

## Compiling single policy file

[!code-csharp[](~/snippets/Snippets.cs#CompileFileCli)]

## Compiling bundle

Create [bundle directory](https://www.openpolicyagent.org/docs/latest/management-bundles/)

[!code-csharp[](~/snippets/Snippets.cs#CompileBundleCli)]

## Compiling policy source

[!code-csharp[](~/snippets/Snippets.cs#CompileSourceCli)]
