# About

`Rego` compiler which uses interop wrapper for subset
of [OPA SDK](https://pkg.go.dev/github.com/open-policy-agent/opa/sdk) for policy bundle compilation and packaging.

**Note**. Due to inclusion of native dependencies, nuget `OpaDotNet.Compilation.Interop` package is ~15MB.

## Versions

| Version | OPA SDK Version | Platforms         |
|---------|-----------------|-------------------|
| v3.0.X  | v1.23.3         | linux-x64 win-x64 |

## Example

```csharp
using OpaDotNet.Compilation.Abstractions;
using OpaDotNet.Compilation.Interop;

var compiler = new RegoInteropCompiler();
var bundleStream = await compiler.CompileFileAsync("example.rego", new() { Entrypoints = ["example/hello"] });

// Use compiled policy bundle.
...
```
