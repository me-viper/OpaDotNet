# Advanced Built-ins

This page covers implementation details for [custom built-in functions](~/articles/evaluation/builtins.md) implemented
via `IOpaCustomBuiltins` and `[OpaCustomBuiltin]`: how arguments are bound, what a built-in may return, how errors
propagate back into policy evaluation, and how to write built-ins whose results stay stable within a single
evaluation.

## Arguments

A method marked with `[OpaCustomBuiltin("name")]` may declare up to four positional parameters, matching the
arguments OPA passes to the built-in. It may optionally declare one additional, trailing parameter of type
`JsonSerializerOptions` or `IOpaCustomBuiltinsContext` — not both — to access evaluation-scoped state:

> [!IMPORTANT]
> Built-in arguments must be JSON-serializable.

```csharp
public class MyBuiltins : IOpaCustomBuiltins
{
    public void Reset()
    {
    }

    // Two positional arguments, no extra parameter.
    [OpaCustomBuiltin("my.concat")]
    public static string Concat(string a, string b) => a + b;

    // Trailing IOpaCustomBuiltinsContext gives access to the cancellation token
    // and the JsonSerializerOptions used for the current evaluation.
    [OpaCustomBuiltin("my.lookup")]
    public static async Task<string> Lookup(string key, IOpaCustomBuiltinsContext context)
    {
        context.CancellationToken.ThrowIfCancellationRequested();
        return await LookupValueAsync(key, context.JsonSerializerOptions);
    }
}
```

Methods can be `static` or instance methods; both are supported identically. Prefer instance methods when a built-in
needs to carry state across calls (combined with `Reset()`, see [below](#implementing-deterministic-functions)) —
otherwise `static` avoids an unnecessary allocation per resolved built-in.

> [!NOTE]
> Generic built-in methods and methods with more than four positional arguments (plus the optional trailing
> parameter) are not supported.

### Sets and non-string keys

Arguments are passed to built-ins as JSON, both to `[OpaCustomBuiltin]` parameters and to `BuiltinArg`, and some Rego
values don't have an exact JSON equivalent:

- JSON has no set type, so sets are converted to arrays: `{"a", "b"}` and `["a", "b"]` look the same and a custom
  built-in can't tell them apart. If the difference matters, check the type in the policy, e.g. with `is_set`, and pass
  the result as another argument.
- JSON object keys are always strings, so other keys are converted to strings: `{1: "a"}` becomes `{"1": "a"}` and
  `{["a", 1]: "b"}` becomes `{"[\"a\",1]": "b"}`.

Two more things to keep in mind, for policy results as well:

- If several keys become the same string, JSON has a duplicate key: `{1: "a", "1": "b"}` becomes `{"1": "a", "1": "b"}`.
  OPA keeps only one of them.
- Elements of a set used as a key are not sorted, so `{{"a", "b"}: 1}` can become `{"[\"b\",\"a\"]": 1}`. OPA sorts them.
  Don't rely on the exact text of such keys.

## Returning results

A `[OpaCustomBuiltin]` method may return:

- Any JSON-serializable value — serialized back to Rego.
- `void` or `Task` — for built-ins that are called only for their side effect or to validate input; a successful
  call resolves to an empty object (`{}`) on the Rego side, and a thrown exception makes the call fail (see
  [Handling exceptions](#handling-exceptions) below).
- `Task<T>` — for asynchronous built-ins; awaited before the result is passed back into the evaluation.

```csharp
[OpaCustomBuiltin("my.validate")]
public static void Validate(string input)
{
    if (!IsValid(input))
        throw new ArgumentException($"invalid input: {input}");
}
```

> [!IMPORTANT]
> `ValueTask` and `ValueTask<T>` return types are not supported. Return `Task` or
> `Task<T>` instead.

> [!IMPORTANT]
> Due to specifics of `wasmtime-dotnet` runtime async built-ins will be forced to complete synchronously (aka `Task.Wait(...)`) before returning results back to OPA.

## Handling exceptions

By default (`WasmPolicyEngineOptions.StrictBuiltinErrors = false`, matching native OPA's default), an exception
thrown from a built-in is swallowed and the built-in call — and, transitively, whatever rule depends on it — becomes
`undefined`. Other, independent rules in the same query are unaffected.

Set `StrictBuiltinErrors = true` to make built-in errors fatal instead: any exception is wrapped and re-thrown.

```csharp
var opts = new WasmPolicyEngineOptions
{
    StrictBuiltinErrors = true,
};
```

Two exception types are handled specially regardless of `StrictBuiltinErrors`:

- `NotImplementedException` always aborts evaluation — throw it to signal "this built-in is intentionally
  unimplemented," which should never be silently treated as `undefined`.
- `OperationCanceledException` (for example from `context.CancellationToken.ThrowIfCancellationRequested()`) is
  translated into a timeout-flavored evaluation error rather than a generic built-in error.

## Implementing deterministic functions

Rego expects a built-in to behave deterministically *within a single evaluation*: repeated calls with the same
arguments during one `Evaluate` should return the same value, the way `time.now_ns()` returns a single frozen
timestamp for the whole query rather than drifting between calls. OpaDotNet resets all built-in state — including any
memoized values — after each evaluation completes, so caching is naturally scoped to one query.

For `[OpaCustomBuiltin]` methods, set `Memorize = true` to get this for free: the arguments are hashed, and the
result of the first call for a given argument set is cached and reused for subsequent calls with the same arguments
during the same evaluation.

```csharp
[OpaCustomBuiltin("my.currentBatchId", Memorize = true)]
public static Guid CurrentBatchId() => Guid.NewGuid();
```

Memoized values are cleared by OpaDotNet itself, you don't need to do anything in `Reset()` for them. Use
`IOpaCustomBuiltins.Reset()` (it has an empty default implementation) to clear any state your own built-ins keep, so it
doesn't leak into the next evaluation.
