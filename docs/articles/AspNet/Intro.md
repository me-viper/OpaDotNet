# Integrating with ASP.NET Core

`OpaDotNet.Extensions.AspNetCore` plugs OPA policy evaluation into ASP.NET Core's authorization system: instead of
writing an `IAuthorizationHandler` by hand, you name a Rego rule as the policy and the package evaluates it against
the current request (or any object you supply) using a pooled `IOpaEvaluator`.

## How it works

- `AddOpaAuthorization` registers an `IAuthorizationPolicyProvider` (`OpaPolicyProvider`) that recognizes any
  authorization policy name of the form `Opa/{module}/{rule}` and turns it into an `OpaPolicyRequirement` instead of
  requiring you to pre-register every policy with `AddAuthorization`.
- An `IOpaPolicySource` (file system, compiled bundle, or configuration — see [Policy sources](#policy-sources))
  compiles or loads a policy bundle on startup and exposes it as an `IOpaEvaluator` factory.
- `IOpaPolicyService` (`PooledOpaPolicyService`) pools evaluators created from that factory and evaluates the named
  entrypoint (`{module}/{rule}`) against an input document.
- `OpaPolicyHandler` (or `OpaPolicyHandler<TResource>`) is the `IAuthorizationHandler` that builds the input document
  and calls `IOpaPolicyService` when an `Opa/...` policy requirement is evaluated.

## Quick start

### 1. Install packages

```sh
dotnet add package OpaDotNet.Extensions.AspNetCore
dotnet add package OpaDotNet.Compilation.Cli
```

`RegoCliCompiler` requires the `opa` CLI tool, see [Cli Compiler](~/articles/compilation/cli.md).

### 2. Create a policy

Create `aspnet/example.rego` file:

[!code-rego[](~/snippets/aspnet/example.rego)]

The application reads the file at runtime, so copy it to the output directory:

```xml
<ItemGroup>
  <None Update="aspnet\**\*" CopyToOutputDirectory="PreserveNewest" />
</ItemGroup>
```

`PolicyBundlePath` is resolved against the current directory of the process.

### 3. Configure the application

[!code-csharp[](~/snippets/AspNetCore.cs#AspNetUsings)]

[!code-csharp[](~/snippets/AspNetCore.cs#AspNetQuickStartServices)]

[!code-csharp[](~/snippets/AspNetCore.cs#AspNetQuickStartApp)]

Run the application with `app.Run()`. `GET /hello` returns `Hi!`.

### Entrypoints

Only rules compiled as entrypoints can be used in `Opa/{module}/{rule}`. There are two ways to declare them:

- Annotate the rule with `# METADATA` and `# entrypoint: true`, as in the policy above. An annotated package is an
  entrypoint too, use `[OpaPolicyAuthorize("example", null)]` to evaluate it.
- List them in `Compiler.Entrypoints` of `OpaAuthorizationOptions`, for example `example/allow`.

Use `/` to separate parts of the package name: a rule `allow` in `package app.orders` is `Opa/app/orders/allow`.

If there are no entrypoints, compilation fails and the application doesn't start. If the requested rule is not an entrypoint,
evaluation fails: the error is logged and the request is denied.

> [!IMPORTANT]
> Call `AddOpaAuthorization` *before* `AddAuthorization`, `AddControllers` or anything else that registers ASP.NET
> Core authorization services. `AddOpaAuthorization` registers `OpaPolicyProvider` and `OpaPolicyHandler` with
> `TryAdd*`, so if the default `IAuthorizationPolicyProvider` or any `IAuthorizationHandler` is already registered,
> they are silently skipped and `Opa/...` policies won't be resolved.

> [!IMPORTANT]
> `AddOpaAuthorization` only wires up services — you still need `AddCompiler<T>()` and one policy source
> (`AddFileSystemPolicySource()`, `AddConfigurationPolicySource(...)`, or `AddPolicySource<CompiledBundlePolicySource>()`)
> or the evaluator has nothing to load. `AddAuthentication()` is required too, even if policies don't need the user:
> without it the application fails to start with `Unable to resolve service for type 'System.TimeProvider'`.

## Requesting a decision

### Attribute-based authorization

`[OpaPolicyAuthorize(module, rule)]` builds the policy name `Opa/{module}/{rule}` for you:

```csharp
[OpaPolicyAuthorize("example", "allow")]
```

This is equivalent to the plain ASP.NET Core `[Authorize]` attribute, since `OpaPolicyProvider` recognizes the
`Opa/...` name directly:

[!code-csharp[](~/snippets/AspNetCore.cs#AspNetAuthorizeAttribute)]

In both cases the default `OpaPolicyHandler` builds the input document from the current `HttpContext` (see
[Policy input](#policy-input)) and evaluates `example/allow`.

### Anonymous users

> [!WARNING]
> `Opa/...` policies don't require an authenticated user. If the rule is satisfied, the request is allowed, even if it's
> anonymous. The fallback policy (`AuthorizationOptions.FallbackPolicy`) doesn't help, because ASP.NET Core ignores it for
> endpoints with authorization attributes.

Either add `[Authorize]`, which applies the default ASP.NET Core policy, or check the user in Rego:

[!code-csharp[](~/snippets/AspNetCore.cs#AspNetRequireUser)]

Checking claims in Rego requires `IncludeClaimsInHttpRequest = true`, otherwise `input.claims` is always empty.

If the policy denies the request, ASP.NET Core challenges anonymous users (401 or redirect to the login page) and forbids
authenticated ones (403).

### Imperative authorization with a custom input

Call `IAuthorizationService.AuthorizeAsync` directly when you want to pass your own object as `input` instead of
deriving it from the request:

[!code-csharp[](~/snippets/AspNetCore.cs#AspNetResourceInput)]

[!code-csharp[](~/snippets/AspNetCore.cs#AspNetImperative)]

`ResourcePolicyInput` is serialized to JSON and becomes `input` on the Rego side. With the camel case naming policy from
the [quick start](#quick-start) the property is available as `input.resource`, without it as `input.Resource` (see
[JSON naming](#json-naming)).

### Handling a specific resource type

The default `OpaPolicyHandler` only activates for `HttpContext`/`HttpRequest` resources. To handle a specific
resource type distinctly, register `OpaPolicyHandler<TResource>` (or a subclass of it) as an additional
`IAuthorizationHandler`:

[!code-csharp[](~/snippets/AspNetCore.cs#AspNetResourceHandler)]

> [!IMPORTANT]
> Register additional handlers *after* calling `AddOpaAuthorization`. If any `IAuthorizationHandler` is already registered,
> `AddOpaAuthorization` doesn't register the default `OpaPolicyHandler`, and `Opa/...` policies are never satisfied for
> regular HTTP requests. Register a handler before `AddOpaAuthorization` only to
> [replace the default one](#custom-authorization-handler).

## Policy input

For attribute-based and `HttpContext`-based authorization, the input document is built by
`IHttpRequestPolicyInput.Build(...)` and includes (names are given for the camel case naming policy, see
[JSON naming](#json-naming)):

- `method`, `scheme`, `host`, `pathBase`, `path`, `queryString`, `query`, `protocol`
- `connection` (remote/local IP and port, client certificate PEM)
- `headers` — only headers whose name matches one of `OpaAuthorizationOptions.AllowedHeaders` (a set of regex
  patterns); by default no headers are forwarded, so you must opt in
- `claims` — only included when `OpaAuthorizationOptions.IncludeClaimsInHttpRequest = true`

[!code-csharp[](~/snippets/AspNetCore.cs#AspNetPolicyInput)]

### JSON naming

By default no naming policy is applied, so policies get C# property names as is: `input.Path`, `input.Method`,
`input.Resource`. Use `AddJsonOptions` to change that:

[!code-csharp[](~/snippets/AspNetCore.cs#AspNetJsonNaming)]

The same options are used to deserialize policy results, for example in a
[custom authorization handler](#custom-authorization-handler). Header names are never changed. See
[JSON serialization](~/articles/evaluation/options.md#json-serialization) for details.

## Policy sources

A policy source is responsible for producing (and, optionally, hot-reloading) a compiled policy bundle. Three are
built in:

| Source                       | Registered via                                                                                             | Loads from                                                                                                                                        |
|------------------------------|------------------------------------------------------------------------------------------------------------|---------------------------------------------------------------------------------------------------------------------------------------------------|
| `FileSystemPolicySource`     | `AddFileSystemPolicySource()`                                                                              | A directory of `.rego`/`data.json`/`data.yaml` files at `OpaAuthorizationOptions.PolicyBundlePath`, compiled with the registered `IRegoCompiler`. |
| `CompiledBundlePolicySource` | `AddPolicySource<CompiledBundlePolicySource>()`                                                            | An already-compiled `.tar.gz` wasm bundle file at `PolicyBundlePath` — no compiler needed.                                                        |
| `ConfigurationPolicySource`  | `AddConfigurationPolicySource(IConfiguration)` or `AddConfigurationPolicySource(Action<OpaPolicyOptions>)` | Policy sources embedded directly in configuration, compiled with the registered `IRegoCompiler`.                                                  |

`ConfigurationPolicySource` reads a map of named policies. The key is the policy name, and each policy has inline Rego
`source` and optional `package` and `data.json`/`data.yaml`:

```yaml
policies:
  p1:
    package: example
    data.yaml: |
      admin: alice
    source: |
      package example

      # METADATA
      # entrypoint: true
      allow if {
        input.user == data.example.admin
      }
```

`package` is the directory of the policy inside the bundle, with `/` as a separator (`p1/t1` for `package p1.t1`). It
defines where the data is available: `data.example` in the sample above, or the root of `data` if `package` is not
specified.

[!code-csharp[](~/snippets/AspNetCore.cs#AspNetConfigurationSource)]

All built-in sources support hot reload:

- `FileSystemPolicySource` and `CompiledBundlePolicySource` watch the file system for changes if
  `OpaAuthorizationOptions.MonitoringInterval > TimeSpan.Zero`.
- `ConfigurationPolicySource` always reacts to `IOptionsMonitor<OpaPolicyOptions>` changes and ignores
  `MonitoringInterval`. The configuration provider must support reloading (e.g. `reloadOnChange: true` for files).

On a successful recompilation the evaluator pool
(`PooledOpaPolicyService`) is swapped out atomically — in-flight evaluations on the old pool finish normally, new
ones use the recompiled policy.

You can implement `IOpaPolicySource` yourself (typically by deriving from the abstract `OpaPolicySource`, which
handles locking, hot-reload change tokens, and pool invalidation for you — implement only
`CompileBundleFromSource`) and register it with `AddPolicySource<T>()`.

## Compiler

`AddCompiler<T>()` registers the `IRegoCompiler` used by any policy source that compiles from `.rego` source
(everything except `CompiledBundlePolicySource`, which needs no compiler):

- `RegoCliCompiler` (`OpaDotNet.Compilation.Cli`) — shells out to the `opa` CLI binary; simplest to set up, requires
  `opa` on `PATH`.
- `RegoInteropCompiler` (`OpaDotNet.Compilation.Interop`) — compiles in-process via the native interop library; no
  external process, but requires the native library to be built/deployed alongside your app.

See [Compilation](~/articles/compilation/compilation.md) for details on both backends.
`OpaAuthorizationOptions.Compiler` (`RegoCompilerOptions`) configures entrypoints, capabilities, and other
compiler-specific options for whichever backend you register.

## Custom built-ins

Register custom built-in functions the same way you would for a bare `IOpaEvaluatorFactory`, via
`AddCustomBuiltins<T>()`. If `T` also implements `ICapabilitiesProvider`, its capabilities are merged into compilation.
Use `AddCustomBuiltins<TBuiltins, TCapabilities>()` when a separate class provides them:

```csharp
cfg.AddCustomBuiltins<MyBuiltins>();
```

Provided capabilities are merged with the ones of `Compiler.CapabilitiesVersion` or, if it's not set, of the OPA version
used by the compiler. If `Compiler.CapabilitiesFilePath` is set, capabilities providers are ignored.

See [Custom Built-in Functions](~/articles/evaluation/builtins.md) and [Advanced Built-ins](~/articles/reference/builtins.md)
for how to implement `IOpaCustomBuiltins`.

## Custom authorization handler

Override `OpaPolicyHandler.HandleRequirementAsync` when a plain allow/deny isn't enough — for example, to surface
structured deny reasons from the policy result instead of a bare boolean:

[!code-csharp[](~/snippets/AspNetCore.cs#AspNetCustomHandlerUsings)]

[!code-csharp[](~/snippets/AspNetCore.cs#AspNetCustomHandler)]

[!code-csharp[](~/snippets/AspNetCore.cs#AspNetCustomHandlerRegister)]

> [!IMPORTANT]
> Register a custom `IAuthorizationHandler` *before* calling `AddOpaAuthorization` — `AddOpaAuthorization` registers
> the default `OpaPolicyHandler` with `TryAddSingleton`, so if any `IAuthorizationHandler` is already registered the
> default handler is not registered at all and yours is the only one handling `Opa/...` requirements.

## Diagnostics

### Metrics

The package publishes metrics with the `OpaDotNet.Extensions.AspNetCore` meter:

| Metric                             | Type          | Tags     | Description                                                  |
|------------------------------------|---------------|----------|--------------------------------------------------------------|
| `opadotnet_policies_allowed`       | Counter       | `policy` | Allowed policy decisions.                                    |
| `opadotnet_policies_denied`        | Counter       | `policy` | Denied policy decisions.                                     |
| `opadotnet_policies_failed`        | Counter       | `policy` | Evaluations failed with an error. These requests are denied. |
| `opadotnet_compilations_succeeded` | Counter       |          | Successful policy compilations, including hot reloads.       |
| `opadotnet_compilations_failed`    | Counter       |          | Failed policy compilations.                                  |
| `opadotnet_evaluator_instances`    | UpDownCounter |          | `IOpaEvaluator` instances which are currently alive.         |

`policy` is the entrypoint, e.g. `example/allow`.

To watch them use [dotnet-counters](https://learn.microsoft.com/dotnet/core/diagnostics/dotnet-counters):

```sh
dotnet-counters monitor -n <process name> --counters OpaDotNet.Extensions.AspNetCore
```

To export them with OpenTelemetry, add the meter with `AddMeter("OpaDotNet.Extensions.AspNetCore")`.

> [!NOTE]
> Allowed and denied decisions are counted by the default handlers. A
> [custom handler](#custom-authorization-handler) which overrides `HandleRequirementAsync` has to count them itself.
> Direct calls to `IOpaPolicyService` are not counted either.

### Logging

Policy evaluation and compilation errors are logged as `Error`, and so are errors thrown by built-in functions. Policy
decisions and output of the Rego `print()` function are logged as `Debug`, so enable it to troubleshoot policies:

```json
{
  "Logging": {
    "LogLevel": {
      "OpaDotNet.Extensions.AspNetCore": "Debug"
    }
  }
}
```

`print()` calls are removed from policies if `Compiler.DisablePrintStatements` is `true`.

## Configuration reference

Key `OpaAuthorizationOptions` (set via `cfg.AddConfiguration(...)`):

| Option                       | Purpose                                                                                                           |
|------------------------------|-------------------------------------------------------------------------------------------------------------------|
| `PolicyBundlePath`           | Directory (source/bundle policy sources) or file (`CompiledBundlePolicySource`) to load policies from.            |
| `Compiler`                   | `RegoCompilerOptions` — entrypoints, capabilities, output path, etc., passed to the registered `IRegoCompiler`.   |
| `EngineOptions`              | `WasmPolicyEngineOptions` for the underlying evaluator (serialization options, strict built-in errors, timeouts). |
| `AllowedHeaders`             | Regex patterns of request headers forwarded into policy input. Empty by default.                                  |
| `IncludeClaimsInHttpRequest` | Include the current user's claims in policy input. `false` by default.                                            |
| `AuthenticationSchemes`      | Authentication schemes `Opa/...` policies are evaluated against.                                                  |
| `MonitoringInterval`         | How often file-based policy sources check for changes. `TimeSpan.Zero` (default) disables their hot reload.       |
| `MaximumEvaluatorsRetained`  | Max pooled `IOpaEvaluator` instances kept alive. Defaults to `Environment.ProcessorCount * 2`.                    |
| `MaximumEvaluators`          | Caps concurrent evaluations; `0` (default) means unbounded.                                                       |

## Samples

Runnable samples live under [`src/Extensions.AspNetCore/samples`](https://github.com/me-viper/OpaDotNet/tree/main/src/Extensions.AspNetCore/samples)
in this repository:

- **WebApp** — attribute-based and imperative authorization, custom resource input.
- **CustomBuiltins** — registering custom built-in functions with `AddCustomBuiltins`.
- **YarpApp** — configuration-based policy source, a custom `OpaPolicyHandler` returning structured deny reasons, and
  gating a YARP reverse proxy behind OPA policies.
