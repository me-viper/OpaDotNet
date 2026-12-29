# Debugging Policies

Use the Rego [print()](https://www.openpolicyagent.org/docs/debugging#using-the-print-built-in-function) function to find out what
happens during policy evaluation:

[!code-rego[](~/snippets/evaluation/print.rego)]

By default the output is discarded. To get it, implement
[IOpaCustomPrinter](xref:OpaDotNet.Wasm.Builtins.IOpaCustomPrinter):

[!code-csharp[](~/snippets/Debugging.cs#PrintUsings)]

[!code-csharp[](~/snippets/Debugging.cs#PrintPrinter)]

The printer is registered the same way as [custom built-ins](builtins.md), so it has to implement `IOpaCustomBuiltins` too:

[!code-csharp[](~/snippets/Debugging.cs#PrintEvaluate)]

- `Print` is called once for every `print()` call and gets its arguments as JSON, so strings are quoted and sets look like
  arrays.
- Undefined and `null` arguments are skipped, like `input.user` in the second call. An undefined argument doesn't make the
  rule undefined.
- If there are several printers, only the last one is used.
- The same printer is used by all evaluators created with these options. Make it thread safe if evaluators run in parallel.

## There is no output

`print()` calls can be removed from the policy during compilation:

- `opa build` removes them unless `--wasm-include-print` is specified:

  ```sh
  opa build -t wasm -b --wasm-include-print -e example/allow ./policies
  ```

- `RegoCliCompiler` and `RegoInteropCompiler` keep them unless `CompilationParameters.DisablePrintStatements` is `true`.
  Consider setting it for production, because printed values can contain sensitive data.

## ASP.NET Core

`OpaDotNet.Extensions.AspNetCore` writes the output of `print()` to the application log at `Debug` level, so you don't need a
printer. See [Logging](../AspNet/Intro.md#logging).

## See also

- [Error Handling](errors.md) - exceptions and undefined results.
- [Handling exceptions](../reference/builtins.md#handling-exceptions) - set `StrictBuiltinErrors` to see errors of built-in
  functions, which are treated as undefined by default.
- [Checking policies](../compilation/cli.md#checking-policies) - find errors in policies without evaluating them.
