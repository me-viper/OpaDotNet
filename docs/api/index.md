# API Reference

Public types of OpaDotNet packages. New to OpaDotNet? Start with the [Quick Start](../articles/HowToStart.md).

## OpaDotNet.Wasm

Evaluates policies compiled to WebAssembly. See [Evaluation basics](../articles/evaluation/basics.md).

| Namespace                                                   | Contains                                                                        |
|-------------------------------------------------------------|---------------------------------------------------------------------------------|
| [OpaDotNet.Wasm](xref:OpaDotNet.Wasm)                       | Evaluators, their factories and options, OPA built-ins, evaluation errors       |
| [OpaDotNet.Wasm.Builtins](xref:OpaDotNet.Wasm.Builtins)     | [Custom built-in functions](../articles/evaluation/builtins.md)                 |
| [OpaDotNet.Wasm.Features](xref:OpaDotNet.Wasm.Features)     | Optional evaluator features which depend on the policy ABI version              |
| [OpaDotNet.Wasm.Validation](xref:OpaDotNet.Wasm.Validation) | Errors of the [bundle signature validation](../articles/compilation/signing.md) |

Start with:

- [OpaBundleEvaluatorFactory](xref:OpaDotNet.Wasm.OpaBundleEvaluatorFactory) and
  [OpaWasmEvaluatorFactory](xref:OpaDotNet.Wasm.OpaWasmEvaluatorFactory) create evaluators from a policy bundle or a
  WASM binary
- [IOpaEvaluator](xref:OpaDotNet.Wasm.IOpaEvaluator) evaluates the policy
- [WasmPolicyEngineOptions](xref:OpaDotNet.Wasm.WasmPolicyEngineOptions) configures the evaluator

## Compilation

Compile Rego sources into policy bundles. See [Compilation basics](../articles/compilation/compilation.md).

| Namespace                                                                     | Contains                                                                              |
|-------------------------------------------------------------------------------|---------------------------------------------------------------------------------------|
| [OpaDotNet.Compilation.Abstractions](xref:OpaDotNet.Compilation.Abstractions) | Compiler interface, compilation parameters and bundle writer shared by both compilers |
| [OpaDotNet.Compilation.Cli](xref:OpaDotNet.Compilation.Cli)                   | [Compiler](../articles/compilation/cli.md) which runs the `opa` CLI                   |
| [OpaDotNet.Compilation.Interop](xref:OpaDotNet.Compilation.Interop)           | [Compiler](../articles/compilation/interop.md) which uses the bundled native library  |

Start with:

- [IRegoCompiler](xref:OpaDotNet.Compilation.Abstractions.IRegoCompiler) and its
  [extension methods](xref:OpaDotNet.Compilation.Abstractions.RegoCompilerExtensions) compile files, directories and
  source code
- [CompilationParameters](xref:OpaDotNet.Compilation.Abstractions.CompilationParameters) sets entrypoints and other
  compilation options
- [BundleWriter](xref:OpaDotNet.Compilation.Abstractions.BundleWriter) builds bundles from code

## OpaDotNet.Extensions.AspNetCore

Uses OPA policies for ASP.NET Core authorization. See the [ASP.NET Core guide](../articles/AspNet/Intro.md). All types are
in the [OpaDotNet.Extensions.AspNetCore](xref:OpaDotNet.Extensions.AspNetCore) namespace.

Start with:

- [ServiceCollectionExtensions](xref:OpaDotNet.Extensions.AspNetCore.ServiceCollectionExtensions) registers OPA
  authorization
- [OpaAuthorizationOptions](xref:OpaDotNet.Extensions.AspNetCore.OpaAuthorizationOptions) configures it
- [OpaPolicyAuthorizeAttribute](xref:OpaDotNet.Extensions.AspNetCore.OpaPolicyAuthorizeAttribute) applies a policy to an
  endpoint
- [IOpaPolicyService](xref:OpaDotNet.Extensions.AspNetCore.IOpaPolicyService) evaluates policies directly
