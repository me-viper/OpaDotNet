---
paths:
  - "src/Wasm/src/DefaultOpaImportsAbi*.cs"
  - "src/Wasm/src/GoCompat/**"
---

# Built-in functions

Built-ins must behave like OPA's own Go implementation, including results for malformed input and edge cases.

## Reference implementation

- Read the OPA source for the version pinned in `src/Compilation/Interop/opa-native/go.mod`, not `main`. Built-ins live
  in `v1/topdown/`. If the module is downloaded, it's in `~/go/pkg/mod/github.com/open-policy-agent/opa@<version>/`.
- When behavior comes from the Go standard library (`net/url`, `crypto/x509`, `time`, `fmt`), read the `golang/go` tag
  matching `.go-version` in that OPA source. The locally installed Go may be a different version and behave differently.
- Don't guess what OPA returns: take it from the source or run the expression with `opa eval` of the pinned version.

## Implementation

- Add a `"name" => ...` arm to the `Func` overload with the matching number of arguments in `DefaultOpaImportsAbi.cs`.
  Put the implementation in the partial for its category (`DefaultOpaImportsAbi.<Category>.cs`).
- Put reimplemented Go behavior (parsing, formatting, JSON shape of Go types) in `GoCompat/`.
- To make a built-in undefined, throw: `OnError` suppresses the exception unless `StrictBuiltinErrors` is set. Returning
  `null` also means undefined; to return a JSON `null`, use `ValidNull.Instance`.

## Tests and docs

- Remove entries from `src/Wasm/gen/ignore.yaml` which the change makes unnecessary.
- Cover edge cases missing from the upstream test cases in `src/Wasm/tests/Sdk*Tests.cs`, e.g. with `RunTestCase` in
  `SdkBuiltinsTests.cs`.
- Add a `CHANGELOG.md` entry. If a built-in was added or its status or known differences changed, run the
  `update-builtins` skill.
