// ReSharper disable RedundantUsingDirective

#pragma warning disable CS0105

using System.Security.Cryptography;

using OpaDotNet.Wasm;

#region CliCompilerUsings

using OpaDotNet.Compilation.Abstractions;
using OpaDotNet.Compilation.Cli;

#endregion

#pragma warning restore CS0105

namespace Snippets;

public partial class DocSamples
{
    [Fact]
    public async Task CliCompilerOptions()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        #region CliCompilerOptions

        var options = new RegoCliCompilerOptions
        {
            // Path to the opa executable. By default it's looked up in PATH.
            OpaToolPath = "opa",

            // Give up if opa runs longer than 30 seconds.
            Timeout = TimeSpan.FromSeconds(30),
        };

        var compiler = new RegoCliCompiler(options: options);

        #endregion

        #region CliCompilerVersion

        var version = await compiler.Version(cancellationToken);
        Console.WriteLine(version.Version);

        #endregion

        Assert.False(string.IsNullOrWhiteSpace(version.Version));
    }

    [Fact]
    public async Task CliCheck()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        #region CliCheck

        var compiler = new RegoCliCompiler();

        var policySource = """
            package example

            allow if {
                user := input.user
                input.role == "admin"
            }
            """;

        var result = await compiler.CheckSourceAsync(
            policySource,
            new()
            {
                // Report unused variables and other suspicious code.
                Strict = true,
                Format = CheckOutputFormat.Json,
            },
            cancellationToken
            );

        if (!result.Success)
            Console.WriteLine(result.Output);

        #endregion

        Assert.False(result.Success);
        Assert.Contains("assigned var user unused", result.Output, StringComparison.Ordinal);
    }

    #region CliCompilationErrors

    private static async Task<Stream?> TryCompileAsync(string policySource, CancellationToken cancellationToken)
    {
        var compiler = new RegoCliCompiler();

        try
        {
            return await compiler.CompileSourceAsync(
                policySource,
                new() { Entrypoints = ["example/allow"] },
                cancellationToken
                );
        }
        catch (RegoCompilationException ex)
        {
            // Return code 1 didn't indicate success.
            // Output: error: 1 error occurred: /policy.rego:3: rego_type_error: undefined function unknown_function
            Console.WriteLine(ex.Message);
            return null;
        }
    }

    #endregion

    [Fact]
    public async Task CliCompilationErrors()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var valid = await TryCompileAsync("package example\n\nallow if { true }", cancellationToken);
        await using var invalid = await TryCompileAsync("package example\n\nallow if { unknown_function(1) }", cancellationToken);

        Assert.NotNull(valid);
        Assert.Null(invalid);
    }

    [Fact]
    public async Task CliExtraArguments()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        using var rsa = RSA.Create(2048);
        var keyPath = Path.Combine(AppContext.BaseDirectory, $"{Guid.NewGuid()}.pem");
        await File.WriteAllTextAsync(keyPath, rsa.ExportRSAPrivateKeyPem(), cancellationToken);

        try
        {
            #region CliExtraArguments

            // Sign the compiled bundle.
            var options = new RegoCliCompilerOptions
            {
                ExtraArguments = $"--signing-alg RS256 --signing-key \"{keyPath}\"",
            };

            var compiler = new RegoCliCompiler(options: options);

            #endregion

            await using var policy = await compiler.CompileBundleAsync(
                "quickstart",
                new() { Entrypoints = ["example/hello"] },
                cancellationToken
                );

            var engineOptions = new WasmPolicyEngineOptions
            {
                SignatureValidation = new()
                {
                    Validation = SignatureValidationType.Required,
                    VerificationKey = rsa.ExportSubjectPublicKeyInfoPem(),
                },
            };

            using var engine = OpaBundleEvaluatorFactory.Create(policy, engineOptions);
            Assert.True(engine.EvaluatePredicate(new { message = "world" }).Result);
        }
        finally
        {
            File.Delete(keyPath);
        }
    }
}