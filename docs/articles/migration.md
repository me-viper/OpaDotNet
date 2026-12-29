# Migration guide

## Rego v1 by default

Starting from `OpaDotNet.Compilation.*` v3.0 and `OpaDotNet.Extensions.AspNetCore` v4.0 policies are compiled as
[Rego v1](https://www.openpolicyagent.org/docs/v0-upgrade), same as OPA does. `if` is required before rule bodies and
`contains` in partial set rules:

```diff
-allow {
+allow if {
     input.user == "admin"
 }

-deny[msg] {
+deny contains msg if {
     msg := "denied"
 }
```

`opa fmt --write --v0-v1 <path>` rewrites policies to the syntax supported by both versions.

If `CapabilitiesVersion` is specified it must be `v1.0.0` or newer. Capabilities file used without `CapabilitiesVersion`
must list `rego_v1` in `features`.

To keep compiling policies as Rego v0 set `RegoVersion` explicitly:

- `CompilationParameters.RegoVersion` if you use `IRegoCompiler`.
- `CheckParameters.RegoVersion` if you check policies with `RegoCliCompiler`.
- `RegoCompilerOptions.RegoVersion` (`Compiler:RegoVersion` in the configuration) if you use
  `OpaDotNet.Extensions.AspNetCore`.

## Compilation packages from v2.x to 3.x

Obsolete `IRegoCompiler` extension methods have been removed from `OpaDotNet.Compilation.Abstractions`. Use methods
which accept `CompilationParameters` instead:

| Removed         | Replacement          |
|-----------------|----------------------|
| `CompileBundle` | `CompileBundleAsync` |
| `CompileFile`   | `CompileFileAsync`   |
| `CompileSource` | `CompileSourceAsync` |
| `CompileStream` | `CompileBundleAsync` |

```diff
-var policyStream = await compiler.CompileFile("example.rego", new[] { "example/hello" });
+var policyStream = await compiler.CompileFileAsync(
+    "example.rego",
+    new CompilationParameters { Entrypoints = ["example/hello"] }
+    );
```

`CompilationParameters.CapabilitiesStream` has been removed as well. Use `CapabilitiesBytes` instead.

`RegoCliCompiler` stores build artifacts in the system temporary directory instead of the directory with policies. If the
temporary directory is not writable, or you use artifacts kept by `RegoCliCompilerOptions.PreserveBuildArtifacts`, set
`CompilationParameters.OutputPath` (`RegoCompilerOptions.OutputPath` in `OpaDotNet.Extensions.AspNetCore`).

If `CancellationToken` is cancelled, `RegoCliCompiler` throws `OperationCanceledException` instead of
`RegoCompilationException`.

## From v2.x to 3.x

### Evaluator factories

Static `OpaEvaluatorFactory` class has been removed. Use static `Create` methods of `OpaBundleEvaluatorFactory` or
`OpaWasmEvaluatorFactory` instead (see [Policy Evaluation](~/articles/evaluation/basics.md)):

```diff
-using var engine = OpaEvaluatorFactory.CreateFromBundle(policyStream);
+using var engine = OpaBundleEvaluatorFactory.Create(policyStream);
```

```diff
-using var engine = OpaEvaluatorFactory.CreateFromWasm(policyStream);
+using var engine = OpaWasmEvaluatorFactory.Create(policyStream);
```

### Custom built-ins

`DefaultBuiltinsFactory` has been removed. The recommended way to implement custom built-ins is `IOpaCustomBuiltins`
with methods marked with `[OpaCustomBuiltin("name")]` instead of extending `DefaultOpaImportsAbi` and overriding
`Func(...)` overloads. Register the implementation via `WasmPolicyEngineOptions`:

```diff
-public class CustomBuiltinsSample : DefaultOpaImportsAbi
-{
-    public override object? Func(BuiltinContext context, BuiltinArg arg1)
-    {
-        if (string.Equals("custom.oneArgBuiltin", context.FunctionName, StringComparison.Ordinal))
-            return $"hello {arg1.AsOrNull<string>()}";
-
-        return base.Func(context, arg1);
-    }
-}
+public class OpaCustomBuiltins : IOpaCustomBuiltins
+{
+    [OpaCustomBuiltin("custom.oneArgBuiltin")]
+    public static string OneArgBuiltin(string arg1) => $"hello {arg1}";
+}
```

```diff
-using var factory = new OpaBundleEvaluatorFactory(
-    policy,
-    null,
-    new DefaultBuiltinsFactory(() => new CustomBuiltinsSample())
-    );
+var opts = new WasmPolicyEngineOptions();
+opts.ConfigureBuiltins(p => p.CustomBuiltins.Add(new OpaCustomBuiltins()));
+
+using var factory = new OpaBundleEvaluatorFactory(policy, opts);
```

If you want to keep existing `DefaultOpaImportsAbi` subclass, assign it to `WasmBuiltinsOptions.DefaultBuiltins`
instead of using `DefaultBuiltinsFactory`:

```diff
-using var factory = new OpaBundleEvaluatorFactory(
-    policy,
-    null,
-    new DefaultBuiltinsFactory(() => new CustomBuiltinsSample())
-    );
+var opts = new WasmPolicyEngineOptions();
+opts.ConfigureBuiltins(p => p.DefaultBuiltins = new CustomBuiltinsSample());
+
+using var factory = new OpaBundleEvaluatorFactory(policy, opts);
```

See [Custom Built-in Functions](~/articles/evaluation/builtins.md) for the complete sample.

### Compilation packages

`OpaDotNet.Compilation.*` packages have moved into the [OpaDotNet](https://github.com/me-viper/OpaDotNet) repository.
Package names and namespaces are unchanged.

## From v1.x to 2.x

In `2.x` release compilation related logic have been moved out `OpaDotNet.Wasm` into separate assembly `OpaDotNet.Compilation.Cli`.
If you were using types from `OpaDotNet.Wasm.Compilation` namespace you will need to do the following changes:

```bash
dotnet add package OpaDotNet.Compilation.Cli
```

```diff
-using OpaDotNet.Wasm.Compilation
+using OpaDotNet.Compilation.Abstractions;
+using OpaDotNet.Compilation.Cli;

var compiler = new RegoCliCompiler();
var policyStream = await compiler.CompileFileAsync(
    "example.rego",
    new CompilationParameters { Entrypoints = ["example/hello"] }
    );

// Use compiled policy.
using var engine = OpaEvaluatorFactory.CreateFromBundle(policyStream);
```

You might also want to check out new [alternative](~/articles/compilation/interop.md) to the Cli compiler.
