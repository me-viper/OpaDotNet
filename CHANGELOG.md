# Changelog

## OpaDotNet 2027.1.1

### OpaDotNet.Wasm v4.0.1

* **Breaking:** Remove net8.0 and net9.0 support
* Implement `crypto.x509.parse_and_verify_certificates_with_options`
* Implement `json.pointer_escape`
* **Breaking:** Fix `crypto.x509.parse_and_verify_certificates` to match OPA:
  * Reject certificates which don't allow server authentication and certificates signed with MD5 or SHA-1
  * Never download missing intermediate certificates or use ones from the operating system store
  * Return verified chain starting from the leaf and without unused certificates
  * Return `[false, []]` for malformed input instead of being undefined
  * Support trust anchors which are not self-signed, unless the chain has name constraints
* **Breaking:** Fix `crypto.x509.parse_certificates` and `crypto.x509.parse_and_verify_certificates` to support DER
  certificate chains and to reject PEM blocks other than `CERTIFICATE`
* **Breaking:** Fix certificate fields returned by `crypto.x509.*` to match OPA:
  * Return all DNS names, email addresses and URIs and never take them from the subject
  * Return `SerialNumber` as a number and `NotBefore` and `NotAfter` in UTC
  * Return subject and issuer names in the original order including multivalued and unknown ones, rename `Id` to
    `Type` in `Names`
  * Return OIDs without dropping repeated components
  * Fix `MaxPathLen` and `MaxPathLenZero`
* **Breaking:** Fix `crypto.parse_private_keys`, `crypto.x509.parse_keypair` and `crypto.x509.parse_rsa_private_key` to
  return numbers without rounding and with the same RSA private exponent as in the key
* **Breaking:** `crypto.parse_private_keys` fails if any of the keys is malformed or not supported (e.g. Ed25519) instead
  of skipping it
* Support EC keys in PKCS#8 format in `crypto.parse_private_keys` and `crypto.x509.parse_keypair`
* Fix `crypto.x509.parse_rsa_private_key` to support EC keys, use the first key of any type and return `null` if there
  are no private keys
* Fix `crypto.x509.parse_certificate_request` and `crypto.x509.parse_keypair` failing for some DER inputs depending on
  their size, support PKCS#1 and SEC 1 DER keys in `crypto.x509.parse_keypair`
* Fix `crypto.x509.parse_certificates` being undefined for an empty string
* Return all certificate fields supported by OPA from `crypto.x509.*`, including `ExtKeyUsage`, `IPAddresses`, `URIs`,
  `PublicKey`, `SignatureAlgorithm`, name constraints, policies and OCSP, CRL and issuer URLs
* Return all fields supported by OPA from `crypto.x509.parse_certificate_request`, not only the subject
* Return the whole certificate chain and `Leaf` from `crypto.x509.parse_keypair`
* **Breaking:** `crypto.x509.*` reject certificates and certificate requests with malformed or duplicate extensions and
  malformed or unsupported public keys
* Fix evaluation failing if a built-in accepts or returns a string ending with a backslash
* Fix evaluation failing or returning malformed values if data passed to or returned from a built-in has a `__rego_set`
  key but is not a set, is nested 64 levels deep or is serialized with `WriteIndented`
* **Breaking:** Remove `BuiltinArg.Raw`, `RegoValueFormat` and the `format` parameter of `BuiltinArg.As<T>` and
  `BuiltinArg.AsOrNull<T>`. Custom built-ins always get sets as arrays and can't tell them apart, use
  `BuiltinArg.RawJson` instead of `BuiltinArg.Raw`
* **Breaking:** Fix `sprintf` and `object.subset` to support objects with non-string keys and not to treat arrays like
  `[{"__rego_set":[...]}]` as sets
* **Breaking:** Fix `object.subset` to fail like OPA if arguments are not objects, arrays or sets
* **Breaking:** Fix `time.format` to fail like OPA if the argument is a set
* **Security:** Fix external data returned from built-ins (e.g. claims from `io.jwt.decode_verify` or `yaml.unmarshal`
  result) being converted to a set if it looks like `[{"__rego_set":[...]}]`
* **Breaking:** `[{"__rego_set":[...]}]` returned from a custom built-in is an ordinary array and not a set
* **Breaking:** Fix `json.patch` to match OPA: support sets and objects with non-string keys in documents and patch
  values, paths specified as arrays and paths which go through sets
* **Breaking:** Fix `net.cidr_contains_matches` to return non-string object keys unchanged and to fail if a CIDR is
  specified as a set
* **Breaking:** Fix `sprintf` to format strings, `null`, arrays, objects and sets like OPA: strings are neither escaped nor
  stripped of quotes, objects and sets are sorted and can be nested
* **Breaking:** Fix `sprintf` to support integers of any size and to format negative numbers with `%b`, `%o` and `%x` and
  round floats like OPA
* Fix `urlquery.encode` and `urlquery.encode_object` to escape the same characters of values as OPA and always use
  uppercase hex
* **Security:** Fix bundle signature validation accepting bundles with renamed entries (e.g. `/data.json` renamed to
  `xdata.json`), which allowed to remove signed data from the bundle
* **Breaking:** Reject unsigned bundles if `VerificationKey` or `VerificationKeyPath` is specified and
  `SignatureValidationType` is `Default`
* **Breaking:** Reject bundles signed with a scope different from the expected one, add
  `SignatureValidationOptions.Scope`
* **Breaking:** If `CachePath` is specified, `OpaBundleEvaluatorFactory` validates the bundle when it's created and not
  only when it creates an evaluator
* Fix bundle signature validation to accept bundles OPA does: signed with ECDSA keys in PEM format or short HMAC secrets,
  with a large number of files, with data containing emoji and some other characters, with `data.yaml` or nested
  `data.json`
* Support patterns in `SignatureValidationOptions.ExcludeFiles`
* Use `VerificationKeyPath` if `VerificationKey` is empty
* Always throw `BundleSignatureValidationException` if the signature or the verification key is malformed
* Support ECDSA public keys in PEM format in `io.jwt.*`
* **Breaking:** Fix `time.add_date` to roll over like OPA instead of using the last day of the month: a month after
  January 31 is March 3. Keep nanoseconds and accept whole numbers with a fractional part (e.g. `1.0`)
* Support `d`, `w` and `y` units and compound durations (e.g. `1d2h30m`) in `time.parse_duration_ns`, fail on overflow
* Fix `time.parse_rfc3339_ns` and `time.parse_ns` returning wrong nanoseconds for fractions with leading zeros or
  8 digits, support more than 9 digits
* Fix `time.parse_ns` failing for custom layouts with `Z07:00` or `-07:00`
* **Breaking:** Fix `sprintf` width and precision to match OPA: pad with zeros if width starts with `0`, count code points
  and not UTF-16 characters, truncate strings to the precision
* Support strings and other non-numeric values with `%x` and `%X` in `sprintf`
* **Breaking:** Fix `units.parse` and `units.parse_bytes` to match OPA: support exponents and numbers of any size, reject
  the ones with too large exponents, round to 10 fractional digits. `units.parse_bytes` supports negative numbers
* **Breaking:** `net.cidr_contains_matches` rejects bare IP addresses in the first argument
* Fix `net.cidr_merge` to treat IPv4-mapped IPv6 addresses as IPv4
* **Breaking:** Throw `OpaEvaluationException` if external data passed to `SetDataFromRawJson` or `SetDataFromStream`, or
  `data.json` of the bundle is malformed, instead of evaluating policies without the data
* **Breaking:** Fix `SetDataFromRawJson` and `SetDataFromStream` keeping previous external data if the new one is empty or
  `null`
* Fix `SetDataFromStream` truncating data if the stream returns it in parts
* Fix `trace` making the rule undefined
* Fix `IUpdateDataFeature.UpdateDataPath` corrupting data if the value is not a valid JSON. Now it throws
  `OpaEvaluationException`
* Fix data updates failing after an unsuccessful `IUpdateDataFeature` call

### OpaDotNet.Extensions.AspNetCore v4.0.1

* **Breaking:** Remove net8.0 and net9.0 support
* **Breaking:** `RegoCompilerOptions.RegoVersion` is `V1` by default, so policies are compiled as Rego v1. Set it to
  `V0` to compile policies which use the old syntax or capabilities older than OPA v1.0.0
* **Breaking:** If `CapabilitiesVersion` is not set, merge capabilities from `ICapabilitiesProvider` with capabilities of
  the OPA version used by the compiler instead of replacing all standard built-ins. Use `CapabilitiesFilePath` to
  restrict built-ins
* `AddCustomBuiltins<T>()` registers capabilities if `T` implements `ICapabilitiesProvider`
* Support non-seekable streams returned by `ICapabilitiesProvider`
* Log a warning if `CapabilitiesFilePath` is set and capabilities providers are ignored
* **Breaking:** `OpaPolicyHandler` logs policy evaluation errors and denies the request instead of throwing, same as
  `OpaPolicyHandler<TResource>`
* Fix policy hot reload and evaluations hanging after a cancelled evaluation or a failure to create an evaluator
* Fix queued evaluations delaying policy hot reload if `MaximumEvaluators` is set
* Fix running evaluations failing when `IOpaPolicyService` is disposed
* Fix concurrent policy compilations after a cancelled one
* Fix evaluator creation failing during policy hot reload
* Fix application failing to start if `AddAuthentication` is not called
* Fix requests denied if `IncludeClaimsInHttpRequest` is set and a claim value starts with `[` but is not a JSON array.
  Such values are passed to the policy as strings
* Add XML documentation to the package

### OpaDotNet.Compilation.Abstractions v3.0.0

* **Breaking:** Remove net8.0 and net9.0 support
* **Breaking:** `CompilationParameters.RegoVersion` is `V1` by default, so policies are compiled as Rego v1. Set it to
  `V0` to compile policies which use the old syntax or capabilities older than OPA v1.0.0
* **Breaking:** Remove obsolete `CompileBundle`, `CompileFile`, `CompileSource` and `CompileStream` extension methods. Use
  `CompileBundleAsync`, `CompileFileAsync` and `CompileSourceAsync` instead
* **Breaking:** Remove obsolete `CompilationParameters.CapabilitiesStream`. Use `CapabilitiesBytes` instead
* Fix `BundleWriter.MergeCapabilities` dropping `features`, `future_keywords`, `allow_net` and `wasm_abi_versions` of the
  second file

### OpaDotNet.Compilation.Cli v3.0.0

* **Breaking:** Remove net8.0 and net9.0 support
* **Breaking:** `CheckParameters.RegoVersion` is `V1` by default
* **Breaking:** Fix `CheckBundleAsync` and `CheckAsync` always succeeding for streams if `IsBundle` is not set
* **Breaking:** Store build artifacts in the system temporary directory instead of the policy or application directory if
  `OutputPath` is not specified
* **Breaking:** Throw `OperationCanceledException` instead of `RegoCompilationException` if `CancellationToken` is
  cancelled
* **Breaking:** Reject policies which are not compatible with both Rego v0 and v1 if `RegoVersion` is `V0CompatV1`
* **Breaking:** Use `CapabilitiesFilePath` if both `CapabilitiesFilePath` and `CapabilitiesBytes` are specified
* **Breaking:** Resolve relative `CheckParameters.Schema` against the current directory instead of the application
  directory
* Support compilation and checking of policy source code from streams
* Implement `RegoCliCompilerOptions.Timeout`
* Fix capabilities being added to policy data when a directory is compiled with `IsBundle` set to `false`
* Fix temporary capabilities files not being deleted on Linux and after errors
* Fix deleting the file specified in `CapabilitiesFilePath` if it has the `Temporary` attribute
* Fix paths with spaces in `CheckAsync` and paths with a trailing directory separator on Windows
* Fix non-ASCII characters in error messages on Windows

### OpaDotNet.Compilation.Interop v3.0.0

* **Breaking:** Remove net8.0 and net9.0 support
* Support OPA SDK v1.23.3
* **Security:** Policies calling `json.is_valid` must be recompiled: modules compiled by OPA before v1.23.3 can corrupt
  their memory and return wrong results for later evaluations (GHSA-7f3v-xhx9-r8wj)
* **Breaking:** Fix compilation from streams and source code ignoring `Ignore` and not checking syntax of policies against
  the specified capabilities. Same as for paths, `rego_version` is written to the bundle manifest
* **Breaking:** If the same built-in is defined in custom capabilities and in capabilities of `CapabilitiesVersion`, use
  the custom one
* Fix paths, entrypoints, revision, capabilities and error messages with non-ASCII characters on Windows
* Fix compilation from non-seekable streams and streams which return data in parts
* Throw `RegoCompilationException` instead of terminating the process if the OPA compiler panics
* Run compilation on the thread pool and don't start it if `CancellationToken` is cancelled
* Throw `RegoCompilationException` instead of `FileNotFoundException` if `CapabilitiesFilePath` doesn't exist
* Support `CapabilitiesBytes` starting with UTF-8 BOM

## OpaDotNet 2026.2.2

### OpaDotNet.Wasm v3.3.0

* Support net11.0
* Fix `units.parse` and `units.parse_bytes` returning imprecise results for fractional amounts (e.g.
  `units.parse("1.2")` returned `1.1999999999999999555910790150` on .NET 11)
* Fix `uri.parse` and `uri.is_valid` to match Go `net/url`: validate userinfo, host escapes and port, and report
  `raw_path` like OPA
* Fix built-in arguments with number literals without a leading zero (e.g. `.5`) evaluating as undefined
* Fix `yaml.is_valid` and `yaml.unmarshal` with multi-document YAML
* Fix `uuid.parse` to return time, clock sequence, node and DCE id/domain for version 1 and 2 UUIDs, and to accept
  an uppercase `URN:UUID:` prefix
* Fix calling `SetData*` more than once failing with `opa_heap_blocks_stash() consistency check failed` for ABI 1.3
  policies
* Fix `net.cidr_contains_matches` not matching a bare IP against CIDRs with a prefix longer than /24 (e.g.
  `10.0.0.5/32`); a bare IP is now a single host
* Fix `net.cidr_merge` with bare IPv4 addresses to use the classful default mask like OPA (e.g. `10.0.0.1` →
  `10.0.0.1/8`) instead of always /24
* Fix `net.cidr_expand` accepting a bare IP address; like OPA it now requires a prefix length
* Throw `OpaEvaluationException` instead of an internal exception type when policy evaluation is aborted (e.g.
  conflicting rule values)
* Update `YamlDotNet` to 18.1.2 (GHSA-r5w3-c3gf-w53h) and `System.IdentityModel.Tokens.Jwt` to 8.26.0, which brings in
  the fixed `Microsoft.Bcl.Cryptography` 10.0.16 (GHSA-jhxf-6qff-p2jg)
* Update `JsonSchema.Net` to 9.7.3 and `JsonPatch.Net` to 5.1.1

### OpaDotNet.Extensions.AspNetCore v3.3.0

* Support net11.0
* Update `OpaDotNet.Wasm`

### OpaDotNet.Compilation.Abstractions v2.2.5

* Support net11.0

### OpaDotNet.Compilation.Cli v2.4.2

* Support net11.0
* Update `OpaDotNet.Compilation.Abstractions`

### OpaDotNet.Compilation.Interop v2.4.2

* Support net11.0
* Support OPA SDK v1.22.2
* Update `OpaDotNet.Compilation.Abstractions`

## OpaDotNet 2026.2.1

### OpaDotNet.Wasm v3.2.18

* Support evaluation timeout `WasmPolicyEngineOptions.Timeout`
* Add async built-ins support
* Implement `uri.is_valid` and `uri.parse`
* Implement `strings.split_n`
* Fix `strings.count` when substring is empty
* Fix `graph.reachable_paths`
* Fix custom built-ins returning `Task` reporting success when cancelled
* Fix custom built-in exceptions being wrapped in `AggregateException` or losing their stack trace
* Fix memoized custom built-ins running more than once on concurrent calls or caching failures
* Fix `EST`/`EDT` time zone abbreviations on Linux distributions without legacy tzdata (e.g. Ubuntu 24.04+)
* Improve disposal of evaluators and evaluator factories
* Update Wasmtime to v48
* Update YamlDotNet to v18 and Yaml2JsonNode to v3
* Update JsonSchema.Net to v9 and JsonPatch.Net to v5
* Update IPNetwork2 to v5

### OpaDotNet.Extensions.AspNetCore v3.2.20

* Update `OpaDotNet.Wasm`

### OpaDotNet.Compilation.Abstractions v2.2.4

* Support UTF8 entries with BOM in `BundleWriter`

### OpaDotNet.Compilation.Cli v2.3.4

* Update `OpaDotNet.Compilation.Abstractions`

### OpaDotNet.Compilation.Interop v2.3.4

* Support OPA SDK v1.19.0
* Update `OpaDotNet.Compilation.Abstractions`

## OpaDotNet 2025.2.1

.NET 10 support

### OpaDotNet.Wasm

* Implement `json.marshal_with_options`

## OpaDotNet 2025.1.1

### OpaDotNet.Wasm

* Major release

### OpaDotNet.Compilation.Abstractions

* Major release

### OpaDotNet.Compilation

* Major release

### OpaDotNet.Extensions

* Major release

## OpaDotNet.Compilation v2.0.0 (2024-08-06)

### Bug Fixes

* Cli compiler should use relative path when compiling from stream ([91b7c2e](https://github.com/me-viper/OpaDotNet.Compilation/commit/91b7c2ebd62387eafa65509812763dc1e6892968))

### Features

* Support new compiler flags ([8e9954a](https://github.com/me-viper/OpaDotNet.Compilation/commit/8e9954a1aabdefa0199788863a8b4434ab802a75))

### BREAKING CHANGES

* `RegoCompilerOptions` class have been removed. All compilation options are configured using `CompilationParameters`

## OpaDotNet.Compilation v1.7.4 (2024-08-06)

### Bug Fixes

* Fix interop parameters marshaling

## OpaDotNet.Compilation v1.7.3 (2024-06-14)

### Bug Fixes

* Fix interop compiler to parse metadata when compiling from stream

## OpaDotNet.Compilation v1.7.2 (2024-06-13)

### Features

* Improve interop compilation from stream

## OpaDotNet.Compilation v1.7.1 (2024-06-12)

### Bug Fixes

* Prevent OpaGetVersion from leaking memory

## OpaDotNet.Compilation v1.7.0 (2024-05-15)

### Features

* Bump OPA version to v0.64.1
* Update dependencies

## OpaDotNet.Extensions v2.4.1 (2024-02-12)

### Features

* Bump dependencies

## OpaDotNet.Wasm v2.5.0 (2024-02-09)

### Bug Fixes

* `TryGetRegoSet<T>` fails when `T` is JsonNode ([c9f28cb](https://github.com/me-viper/OpaDotNet/commit/c9f28cb8fa8da6567a983421f8b2a9c6c17617ea))

### Features

* [#1](https://github.com/me-viper/OpaDotNet/issues/1). Implement missing built-ins:
  * time.format
  * time.parse_ns
  * graph.reachable_paths
  * uuid.parse
  * object.subset
  * crypto.parse_private_keys
  * crypto.x509.parse_and_verify_certificates
  * crypto.x509.parse_certificates
  * crypto.x509.parse_certificate_request
  * crypto.x509.parse_keypair
  * crypto.x509.parse_rsa_private_key

## OpaDotNet.Compilation v1.6.1 (2024-02-09)

### Features

* Move OpaDotNet.Compilation.Abstractions into separate repository ([821738d](https://github.com/me-viper/OpaDotNet.Compilation/commit/821738d7f1609120ce7429b48bdb90a1ec97d4cd))
* Fix [#5] Opa.Interop compiler fails on older ubuntu versions (20.04)

## OpaDotNet.Extensions v2.4.0 (2024-01-30)

### Bug Fixes

* [#6](https://github.com/me-viper/OpaDotNet.Extensions/issues/6). Fix claim serialization ([98ea380](https://github.com/me-viper/OpaDotNet.Extensions/commit/98ea380f12fd879f876b6215428253bd14ceb8f6))

### Features

* Allow creating IHttpRequestPolicyInput instances for extensibility ([39dbc25](https://github.com/me-viper/OpaDotNet.Extensions/commit/39dbc255d82f5121aab5ad224a605af3e7f24455))
* Allow to specify applicable authentication schemes ([e2ce5de](https://github.com/me-viper/OpaDotNet.Extensions/commit/e2ce5de387fc9bccc5f2b6c84e3068579fd884b5))
* Bump OpaDotNet version ([3a72ad2](https://github.com/me-viper/OpaDotNet.Extensions/commit/3a72ad260338675592f74b1d902715141866e2d0))

## OpaDotNet.Wasm v2.4.1 (2024-01-26)

### Bug Fixes

* [#26](https://github.com/me-viper/OpaDotNet/issues/26). time.now_ns() should return time in UTC ([2eb1190](https://github.com/me-viper/OpaDotNet/commit/2eb1190d3d5fede52e795e1dbcae44ca89cce831))
* [#27](https://github.com/me-viper/OpaDotNet/issues/27), [#28](https://github.com/me-viper/OpaDotNet/issues/28). Fix token validation. ([3833e2d](https://github.com/me-viper/OpaDotNet/commit/3833e2dd1096069c09d1a0d683ac725ac3150a5b))
* Fallback to default lifetime validation if time constraint is not set ([ac6210d](https://github.com/me-viper/OpaDotNet/commit/ac6210d6785f7963e13ad7ddb8ea4188d2d6968e))

## OpaDotNet.Extensions v2.3.0 (2024-01-15)

### Bug Fixes

* [#5](https://github.com/me-viper/OpaDotNet.Extensions/issues/5). Fix AuthorizationPolicyProvider composition ([3bf0ad7](https://github.com/me-viper/OpaDotNet.Extensions/commit/3bf0ad762c2f9a512a7b761cc2f01932ed9c7ab6))

## OpaDotNet.Wasm v2.4.0 (2024-01-10)

### Bug Fixes

* [#24](https://github.com/me-viper/OpaDotNet/issues/24). Fix strings.sprintf function to use JsonSerializerOptions ([e69d916](https://github.com/me-viper/OpaDotNet/commit/e69d916f25d6070a83732e46924eb77f432ea1f5))

### Features

* Update dependencies ([9158856](https://github.com/me-viper/OpaDotNet/commit/9158856d2de0415d68ecb37953307fa1d87d94c2))

## OpaDotNet.Compilation v1.6.0 (2024-01-10)

### Features

* Bump OPA version to v0.60.0
* Update dependencies

## OpaDotNet.Extensions v2.2.0 (2024-01-10)

### Features

* Update dependencies ([0ac41b6](https://github.com/me-viper/OpaDotNet.Extensions/commit/0ac41b6bcedba9b98901bb735ea2a49cfcd6d568))

## OpaDotNet.Compilation v1.5.0 (2023-11-23)

### Features

* Support net8.0
* Bump OPA version to v0.58.0

## OpaDotNet.Wasm v2.3.0 (2023-11-21)

### Features

* [#23]. Support net8.0 ([9b7f79b](https://github.com/me-viper/OpaDotNet/commit/9b7f79bcfc51113691f9f753ad477cd58c692a89))

## OpaDotNet.Extensions v2.1.0 (2023-11-21)

### Features

* [#3](https://github.com/me-viper/OpaDotNet.Extensions/issues/3). Support net8.0 ([c702cba](https://github.com/me-viper/OpaDotNet.Extensions/commit/c702cba2dc32206612ecd4b5d683f42d03bb078c))
* [#4](https://github.com/me-viper/OpaDotNet.Extensions/issues/4). Support precompiled bundles ([d5e5ace](https://github.com/me-viper/OpaDotNet.Extensions/commit/d5e5ace324234d0cbb05b99830b5e76b3092033a))

## OpaDotNet.Compilation v1.4.1 (2023-10-10)

### Features

* Add helper to build BundleWriter from directory
* Add ignore parameter for Cli and Interop compilers

## OpaDotNet.Wasm v2.2.0 (2023-10-09)

### Bug Fixes

* print() does not respect json serialization options ([a47356f](https://github.com/me-viper/OpaDotNet/commit/a47356f76df68a6f36cdd8a54ff3b74def809bf8))

### Features

* [#1](https://github.com/me-viper/OpaDotNet/issues/1). Implement missing builtins ([8412dba](https://github.com/me-viper/OpaDotNet/commit/8412dba2f572a469e55b208519b7eecfa658b6ad))
  * glob.quote_meta
* [#21](https://github.com/me-viper/OpaDotNet/issues/21). Implement new buildins ([8ee6944](https://github.com/me-viper/OpaDotNet/commit/8ee6944dca0bb139f2db1a60fc2a7f95e2a7b286))
  * numbers.range_step
* Close [#22](https://github.com/me-viper/OpaDotNet/issues/22). Use JavaScriptEncoder.UnsafeRelaxedJsonEscaping by default ([aa9b962](https://github.com/me-viper/OpaDotNet/commit/aa9b962e04d67555763962fa85b4609f8852fe1f))

## OpaDotNet.Compilation v1.4.0 (2023-10-05)

### Features

* Provide API to merge capabilities ([e847732](https://github.com/me-viper/OpaDotNet.Compilation/commit/e847732790bc16b844a7938db40fd9c79877b97b))
* Redesign compilation API ([2028f9e](https://github.com/me-viper/OpaDotNet.Compilation/commit/2028f9ee73e64e54514f30121ea6fd78d026e2c4))

## OpaDotNet.Compilation v1.3.2 (2023-10-04)

### Features

* Bump OPA version to v0.57.0 ([ab6dceb](https://github.com/me-viper/OpaDotNet.Compilation/commit/ab6dceb7a5a616af77d719fc262d23ccc65a08f3))

## OpaDotNet.Wasm v2.1.1 (2023-09-29)

### Features

* [#11](https://github.com/me-viper/OpaDotNet/issues/11). Implement print() ([274fcfb](https://github.com/me-viper/OpaDotNet/commit/274fcfb0ed3c0c481ab37e547045b5b44e927bf1))

## OpaDotNet.Wasm v2.1.0 (2023-09-28)

### Features

* Update dependencies ([c4d591b](https://github.com/me-viper/OpaDotNet/commit/c4d591bab62f83c3efa8be1833e6d9afbda2e130))

## OpaDotNet.Extensions v2.0.0 (2023-09-28)

### Bug Fixes

* Fail if configuration has no policies ([948464c](https://github.com/me-viper/OpaDotNet.Extensions/commit/948464c540c3618f38114f27e94f38c40de2a4f9))
* Fix building bundles from configuration ([ada70b6](https://github.com/me-viper/OpaDotNet.Extensions/commit/ada70b6e0ddc23335409d892acd4228949f5c5e7))
* Fix file system monitoring in kubernetes ([4033f54](https://github.com/me-viper/OpaDotNet.Extensions/commit/4033f545815d3e1429b8275d67afdf65d1f06ec4))

### Features

* Add more ServiceCollection helpers ([5c7488f](https://github.com/me-viper/OpaDotNet.Extensions/commit/5c7488f7ffe83581b53cd3ba3f946986ea539416))
* Improve changes detection to avoid unneeded recompilation ([b767367](https://github.com/me-viper/OpaDotNet.Extensions/commit/b7673672e522a3f43023c1ccf1f54910f051299e))
* Improve PolicyHandler extensibility ([8c88c27](https://github.com/me-viper/OpaDotNet.Extensions/commit/8c88c272332729abe5afe19312ca150a3d8eb1b5))
* Update dependencies ([c4ed3d4](https://github.com/me-viper/OpaDotNet.Extensions/commit/c4ed3d42c42ea3f4298ecb79548cc03936d2d4fb))
* Support custom ABI imports ([3f16d5a](https://github.com/me-viper/OpaDotNet.Extensions/commit/3f16d5abd851a53f47bd847153b7d25ebb6817e6))

## OpaDotNet.Compilation v1.3.0 (2023-09-27)

### Bug Fixes

* Closes [#1](https://github.com/me-viper/OpaDotNet.Compilation/issues/1), [#2](https://github.com/me-viper/OpaDotNet.Compilation/issues/2). Use tempfs to avoid creating temporary files ([f5490c3](https://github.com/me-viper/OpaDotNet.Compilation/commit/f5490c371a80ea39deb0d2ab5f0fb7c8fde93853))
* Improve error handling ([c0f9b15](https://github.com/me-viper/OpaDotNet.Compilation/commit/c0f9b15a88e2dde80ef8d89bb407e2e1d2969cac))

### Features

* Bump OPA dependencies to v0.56.0 ([9d4759d](https://github.com/me-viper/OpaDotNet.Compilation/commit/9d4759d0b99a8a6a3ba612ae65a54c9a99e7ba87))

## OpaDotNet.Compilation v1.2.2 (2023-09-18)

### Bug Fixes

* Interop compiler is not removing temporary artifacts ([a52ac06](https://github.com/me-viper/OpaDotNet.Compilation/commit/a52ac06617e0dbd627197a38d2e158efe963caa3))

## OpaDotNet.Compilation v1.2.1 (2023-09-18)

### Bug Fixes

* Interop compiler is not removing temporary artifacts ([a52ac06](https://github.com/me-viper/OpaDotNet.Compilation/commit/a52ac06617e0dbd627197a38d2e158efe963caa3))

## OpaDotNet.Compilation v1.2.0 (2023-08-23)

### Bug Fixes

* Support building bundle from bundle in Cli compiler ([6b17a56](https://github.com/me-viper/OpaDotNet.Compilation/commit/6b17a5619320f1c78bfff49f726937a9ea91665a))
* Normalize path handling for bundles ([1987a1d](https://github.com/me-viper/OpaDotNet.Compilation/commit/1987a1d13a328e37bbe7a6ae1bfbbe9de128a43f))

### Features

* Implement API to construct bundles ([5425be1](https://github.com/me-viper/OpaDotNet.Compilation/commit/5425be1a25200f690ba1fcc27edf73c1ce8fa38d))
* Support compilation from bundle Stream ([310c92f](https://github.com/me-viper/OpaDotNet.Compilation/commit/310c92feed48e0d1704799efaa2a34d1005c1aed))
* Improve interop compiler ([e6d0a5e](https://github.com/me-viper/OpaDotNet.Compilation/commit/e6d0a5e469c4e7cbfeff2790f90375075bf7cc32))
* Support more compiler flags ([6381238](https://github.com/me-viper/OpaDotNet.Compilation/commit/6381238585147f05ef98d285f354810c2bb9ac03))

## OpaDotNet.Wasm v2.0.0 (2023-08-18)

### Features

* Migrate to the new compilation infrastructure ([1e3815a](https://github.com/me-viper/OpaDotNet/commit/1e3815aa10d592a0d17c7cb74fd0375993e20973))

### BREAKING CHANGES

* Compilation logic have been moved from OpaDotNet.Wasm to OpaDotNet.Compilation.Cli assembly

## OpaDotNet.Compilation v1.1.3 (2023-08-18)

### Bug Fixes

* Do bundle path normalization for interop compiler
* Do source file path normalization for interop compiler

## OpaDotNet.Extensions v1.1.0 (2023-08-18)

### Features

* Switch to new compilation backend ([b87e99b](https://github.com/me-viper/OpaDotNet.Extensions/commit/b87e99bd025cf271a03519112ed636b8a895f7e6))

## OpaDotNet.Compilation v1.1.1 (2023-08-17)

### Bug Fixes

* Fix entrypoints array construction

## OpaDotNet.Compilation v1.1.0 (2023-08-17)

### Bug Fixes

* Fix invalid interop call
* Fix nuget package health warnings

### Code Refactoring

* Improve naming. Support future extensions

### BREAKING CHANGES

* Native interface have been changed

## OpaDotNet.Extensions v1.0.5 (2023-08-17)

### Features

* Fix nuget package health warnings

## OpaDotNet.Extensions v1.0.4 (2023-08-16)

### Features

* Update OpaDotNet.Wasm to v1.4.0

## OpaDotNet.Wasm v1.4.0 (2023-08-15)

### Bug Fixes

* `CapabilitiesVersion` option should not be ignored if there is no custom capabilities file

### Features

* Close [#18](https://github.com/me-viper/OpaDotNet/issues/18). Add parameter to treat built-in function call errors as exceptions
* Close [#20](https://github.com/me-viper/OpaDotNet/issues/20). Support compilation from source string

## OpaDotNet.Wasm v1.3.0 (2023-08-09)

### Features

* [#1](https://github.com/me-viper/OpaDotNet/issues/1). Implements missing SDKs:
  * units.parse
  * units.parse_bytes
* [#17](https://github.com/me-viper/OpaDotNet/issues/17). Include error output in RegoCompilationException if compilation fails

## OpaDotNet.Wasm v1.2.1 (2023-07-27)

### Bug Fixes

* Compiler should provide absolute output path to opa cli.

## OpaDotNet.Extensions v1.0.3 (2023-07-27)

### Features

* Improve policy sources change tracking
* Update OpaDotNet.Wasm to v1.2.1

## OpaDotNet.Wasm v1.2.0 (2023-07-25)

### Bug Fixes

* Fixes [#13](https://github.com/me-viper/OpaDotNet/issues/13). Handle empty predicate evaluation
* Fixes [#14](https://github.com/me-viper/OpaDotNet/issues/14). Respect OutputPath when merging capabilities

### Features

* [#1](https://github.com/me-viper/OpaDotNet/issues/1). Implement missing SDKs:
  * json.patch
  * json.match_schema
  * json.verify_schema
  * regex.template_match
  * semver.is_valid
  * semver.compare
  * yaml.is_valid
  * yaml.marshal
  * yaml.unmarshal
* [#12](https://github.com/me-viper/OpaDotNet/issues/12). Factory implementations suitable for creating multiple evaluator instances
* [#16](https://github.com/me-viper/OpaDotNet/issues/16). Provide option to preserve build artifacts

### BREAKING CHANGES

* DefaultOpaImportsAbi.ValueCache property is no longer available. Use DefaultOpaImportsAbi.CacheGetOrAddValue instead
* OpaEvaluatorFactory have been redesigned (see [#12](https://github.com/me-viper/OpaDotNet/issues/12))

## OpaDotNet.Extensions v1.0.2 (2023-07-25)

### Features

* Add JsonOptions configuration ([af93889](https://github.com/me-viper/OpaDotNet.Extensions/commit/af93889905d96be1b5b4ecdd783b3258b2aa4376))

## OpaDotNet.Wasm [v1.1.0](https://github.com/me-viper/OpaDotNet/compare/v1.0.0...v1.1.0) (2023-07-13)

### Bug Fixes

* [#10](https://github.com/me-viper/OpaDotNet/issues/10). Allow returning null in ImportsABI.
* Make compilation options parameter optional.
* Resolve issue with built-ins returning rego sets.

### Features

* [#1](https://github.com/me-viper/OpaDotNet/issues/1). Implement SDK functions:
  * rand.intn
  * indexof_n
  * sprintf
  * strings.any_prefix_match
  * strings.any_suffix_match
  * regex.find_n
  * regex.replace
  * regex.split
  * base64url.encode_no_pad
  * hex.decode
  * hex.encode
  * urlquery.decode
  * urlquery.decode_object
  * urlquery.encode
  * urlquery.encode_object
  * io.jwt.encode_sign
  * io.jwt.encode_sign_raw
  * io.jwt.decode
  * io.jwt.decode_verify
  * io.jwt.verify_es256
  * io.jwt.verify_es384
  * io.jwt.verify_es512
  * io.jwt.verify_hs256
  * io.jwt.verify_hs384
  * io.jwt.verify_hs512
  * io.jwt.verify_ps256
  * io.jwt.verify_ps384
  * io.jwt.verify_ps512
  * io.jwt.verify_rs256
  * io.jwt.verify_rs384
  * io.jwt.verify_rs512
  * time.add_date
  * time.clock
  * time.date
  * time.diff
  * time.now_ns
  * time.parse_duration_ns
  * time.parse_rfc3339_ns
  * time.weekday
  * crypto.hmac.equal
  * crypto.hmac.md5
  * crypto.hmac.sha1
  * crypto.hmac.sha256
  * crypto.hmac.sha512
  * crypto.md5
  * crypto.sha1
  * crypto.sha256
  * net.cidr_contains_matches
  * net.cidr_expand
  * net.cidr_is_valid
  * net.cidr_merge
  * net.lookup_ip_addr
  * uuid.rfc4122
  * semver.compare
  * semver.is_valid
  * opa.runtime
  * trace
* Rego sets serialization
* Support OPA capabilities merging on compilation
