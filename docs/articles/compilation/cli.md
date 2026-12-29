# OpaDotNet Cli Compiler

Cli compiler is simple wrapper over `opa` CLI tool.

> [!IMPORTANT]
> Internally `RegoCliCompiler` uses `opa` CLI so you need to ensure it is in your `PATH` environment variable or you provided full path in [RegoCliCompilerOptions.OpaToolPath](xref:OpaDotNet.Compilation.Cli.RegoCliCompilerOptions#OpaDotNet_Compilation_Cli_RegoCliCompilerOptions_OpaToolPath).

> [!NOTE]
> `RegoCliCompiler` requires write access to the file system to store intermediate artifacts and outputs. By default it uses a new subdirectory of the system temporary directory. You can override artifacts directory with [CompilationParameters.OutputPath](xref:OpaDotNet.Compilation.Abstractions.CompilationParameters#OpaDotNet_Compilation_Abstractions_CompilationParameters_OutputPath) property. Don't place it inside the directory with policy sources, because `opa` can load artifacts as policy data.

## Install nuget package

```sh
dotnet add package OpaDotNet.Compilation.Cli
```

## Add usings

[!code-csharp[](~/snippets/Snippets.cs#CompilationCliUsings)]

[!code-csharp[](~/snippets/CliCompiler.cs#CliCompilerUsings)]

## Compiling single policy file

[!code-csharp[](~/snippets/Snippets.cs#CompileFileCli)]

## Compiling bundle

Create [bundle directory](https://www.openpolicyagent.org/docs/latest/management-bundles/)

[!code-csharp[](~/snippets/Snippets.cs#CompileBundleCli)]

## Compiling policy source

[!code-csharp[](~/snippets/Snippets.cs#CompileSourceCli)]

## Compilation parameters

[CompilationParameters](xref:OpaDotNet.Compilation.Abstractions.CompilationParameters) are passed to every `Compile*`
method and correspond to `opa build` [flags](https://www.openpolicyagent.org/docs/latest/cli/#build):

| Property                 | `opa build` flag       | Description                                                                                                                             |
|--------------------------|------------------------|-----------------------------------------------------------------------------------------------------------------------------------------|
| `Entrypoints`            | `-e`                   | Rules or packages which can be evaluated, e.g. `example/hello`. Not needed if policies declare them with `# entrypoint: true` metadata. |
| `IsBundle`               | `-b`                   | Source is a bundle. `CompileBundleAsync` sets it for you.                                                                               |
| `RegoVersion`            | `--v0-compatible`      | Rego syntax version, see [Rego version](#rego-version). `V1` by default.                                                                |
| `CapabilitiesVersion`    | `--capabilities`       | OPA version to take capabilities from. See [Capabilities](../reference/capabilities.md).                                                |
| `CapabilitiesFilePath`   | `--capabilities`       | Custom capabilities file. Merged with `CapabilitiesVersion` if both are set.                                                            |
| `CapabilitiesBytes`      | `--capabilities`       | Same as `CapabilitiesFilePath`, but from memory. Ignored if `CapabilitiesFilePath` is set.                                              |
| `Ignore`                 | `--ignore`             | File and directory names to skip, e.g. `.*` or `*_test.rego`.                                                                           |
| `Revision`               | `--revision`           | Revision written to the bundle manifest.                                                                                                |
| `PruneUnused`            | `--prune-unused`       | Exclude dependents of entrypoints.                                                                                                      |
| `FollowSymlinks`         | `--follow-symlinks`    | Follow symlinks when reading sources.                                                                                                   |
| `DisablePrintStatements` | `--wasm-include-print` | Remove `print()` calls from the policy. By default they are kept.                                                                       |
| `Debug`                  | `--debug`              | Write `opa` debug output to the log.                                                                                                    |
| `OutputPath`             |                        | Existing directory for intermediate artifacts, instead of the system temporary directory.                                               |

### Rego version

- `V1` - policies use Rego v1 syntax.
- `V0` - policies use the syntax from before OPA v1.0.
- `V0CompatV1` - policies must be valid in both versions. `opa build` can't verify that, so `RegoCliCompiler` runs
  `opa check --v0-v1` first and fails if the policy isn't compatible.

## Compiler options

[RegoCliCompilerOptions](xref:OpaDotNet.Compilation.Cli.RegoCliCompilerOptions) control how `opa` is run:

[!code-csharp[](~/snippets/CliCompiler.cs#CliCompilerOptions)]

| Option                   | Default           | Description                                                                                        |
|--------------------------|-------------------|----------------------------------------------------------------------------------------------------|
| `OpaToolPath`            | `opa` from `PATH` | Full path to the `opa` executable.                                                                 |
| `Timeout`                | 60 seconds        | Maximum duration of a single `opa` command. Use `Timeout.InfiniteTimeSpan` to disable it.          |
| `ExtraArguments`         | none              | Arguments added to `opa build` as is. Not used by [checks](#checking-policies).                    |
| `PreserveBuildArtifacts` | `false`           | Keep intermediate files, such as the compiled bundle and merged capabilities, for troubleshooting. |

One call can run several `opa` commands, for example to detect the version, export capabilities and build the bundle.
`Timeout` applies to each of them. To limit the whole call use `CancellationToken`.

Use `ExtraArguments` for `opa build` flags which have no corresponding property, for example to
[sign](signing.md) the bundle:

[!code-csharp[](~/snippets/CliCompiler.cs#CliExtraArguments)]

Quote values with spaces yourself and use absolute paths, because `opa` runs in the application directory
(`AppContext.BaseDirectory`) and not in the current one.

> [!WARNING]
> Don't pass secrets in `ExtraArguments`. The command line is logged at `Debug` level and can be visible to other
> processes. Pass a path to the key file instead.

## Checking policies

`RegoCliCompiler` can check policies for errors without compiling them, same as
[`opa check`](https://www.openpolicyagent.org/docs/latest/cli/#check):

[!code-csharp[](~/snippets/CliCompiler.cs#CliCheck)]

| Method             | Source                                                                        |
|--------------------|-------------------------------------------------------------------------------|
| `CheckSourceAsync` | Policy source code.                                                           |
| `CheckFileAsync`   | Policy file.                                                                  |
| `CheckBundleAsync` | Bundle directory, archive or stream.                                          |
| `CheckAsync`       | Path or stream. Set `CheckParameters.IsBundle` to treat the path as a bundle. |

These methods are not part of `IRegoCompiler`, so you need an instance of `RegoCliCompiler`.

Errors in policies don't throw an exception. Instead, [CheckResult](xref:OpaDotNet.Compilation.Cli.CheckResult) has
`Success` set to `false` and `Output` with error details.

In addition to capabilities, `Ignore` and `RegoVersion`, which work the same way as for compilation,
[CheckParameters](xref:OpaDotNet.Compilation.Cli.CheckParameters) has:

| Property    | Default  | Description                                                                                                                                                          |
|-------------|----------|----------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `Strict`    | `false`  | Enable [strict mode](https://www.openpolicyagent.org/docs/latest/policy-language/#strict-mode), which reports unused variables, imports etc.                         |
| `Format`    | `Pretty` | Format of `Output`: text (`Pretty`) or `Json`.                                                                                                                       |
| `MaxErrors` | 10       | Number of errors to report before giving up.                                                                                                                         |
| `Schema`    | none     | JSON [schema](https://www.openpolicyagent.org/docs/latest/policy-language/#using-schemas-to-enhance-the-rego-type-checker) file or directory used for type checking. |

## Handling errors

If compilation fails, `RegoCliCompiler` throws
[RegoCompilationException](xref:OpaDotNet.Compilation.Abstractions.RegoCompilationException). Its message contains the
output of `opa`:

[!code-csharp[](~/snippets/CliCompiler.cs#CliCompilationErrors)]

| Cause                                                                   | Exception                                                          |
|-------------------------------------------------------------------------|--------------------------------------------------------------------|
| Error in the policy, no entrypoints, or built-in is not in capabilities | `RegoCompilationException` with `opa` output in the message        |
| `opa` executable can't be started                                       | `RegoCompilationException`, see `InnerException` for the cause     |
| Capabilities file is missing or malformed                               | `RegoCompilationException`                                         |
| `Timeout` exceeded                                                      | `RegoCompilationException` with inner `OperationCanceledException` |
| Policy file or directory doesn't exist                                  | `FileNotFoundException`                                            |
| `CancellationToken` is cancelled                                        | `OperationCanceledException`                                       |

Pass `ILogger<RegoCliCompiler>` to the constructor to troubleshoot: executed commands and their output are logged at
`Debug` level.

## Getting OPA version

Use `Version` to find out which `opa` is used:

[!code-csharp[](~/snippets/CliCompiler.cs#CliCompilerVersion)]
