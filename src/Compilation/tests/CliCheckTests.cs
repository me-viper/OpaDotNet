using System.Text;
using System.Text.Json;

using Microsoft.Extensions.Logging;

using OpaDotNet.Compilation.Abstractions;
using OpaDotNet.Compilation.Cli;
using OpaDotNet.InternalTesting;

namespace OpaDotNet.Compilation.Tests;

public class CliCheckTests(ITestOutputHelper output)
{
    private readonly ILoggerFactory _loggerFactory = new LoggerFactory([new XunitLoggerProvider(output)]);

    [Fact]
    public async Task CheckBundle()
    {
        var opts = new RegoCliCompilerOptions
        {
            PreserveBuildArtifacts = true,
        };

        var compiler = new RegoCliCompiler(_loggerFactory.CreateLogger<RegoCliCompiler>(), opts);

        var result = await compiler.CheckBundleAsync(
            Path.Combine("TestData", "check"),
            new() { IsBundle = true, Strict = true, Format = CheckOutputFormat.Json },
            TestContext.Current.CancellationToken
            );

        output.WriteLine(result.Output ?? string.Empty);

        Assert.False(result.Success);
        Assert.Equal(1, result.ExitCode);
        Assert.NotNull(result.Output);

        var errJson = JsonDocument.Parse(result.Output);
        errJson.RootElement.TryGetProperty("errors", out var err);

        Assert.True(err.GetArrayLength() > 0);
    }

    [Fact]
    public async Task CheckFile()
    {
        var opts = new RegoCliCompilerOptions
        {
            PreserveBuildArtifacts = true,
        };

        var compiler = new RegoCliCompiler(_loggerFactory.CreateLogger<RegoCliCompiler>(), opts);

        var result = await compiler.CheckFileAsync(
            Path.Combine("TestData", "check", "bad.rego"),
            new() { Strict = true, Format = CheckOutputFormat.Json },
            TestContext.Current.CancellationToken
            );

        output.WriteLine(result.Output ?? string.Empty);

        Assert.False(result.Success);
        Assert.Equal(1, result.ExitCode);
        Assert.NotNull(result.Output);

        var errJson = JsonDocument.Parse(result.Output);
        errJson.RootElement.TryGetProperty("errors", out var err);

        Assert.True(err.GetArrayLength() > 0);
    }

    [Fact]
    public async Task CheckSourceError()
    {
        var opts = new RegoCliCompilerOptions
        {
            PreserveBuildArtifacts = true,
        };

        var compiler = new RegoCliCompiler(_loggerFactory.CreateLogger<RegoCliCompiler>(), opts);
        var src = """
            package ex

            import future.keywords.if

            default test := true

            # METADATA
            # entrypoint: true
            test_entrypoint if {
                a := 1
                true
            }
            """;

        var result = await compiler.CheckSourceAsync(
            src,
            new() { Strict = true, Format = CheckOutputFormat.Json },
            TestContext.Current.CancellationToken
            );

        output.WriteLine(result.Output ?? string.Empty);

        Assert.False(result.Success);
        Assert.Equal(1, result.ExitCode);
        Assert.NotNull(result.Output);

        var errJson = JsonDocument.Parse(result.Output);
        errJson.RootElement.TryGetProperty("errors", out var err);

        Assert.True(err.GetArrayLength() > 0);
    }

    [Fact]
    public async Task CheckSourceOk()
    {
        var opts = new RegoCliCompilerOptions();

        var compiler = new RegoCliCompiler(_loggerFactory.CreateLogger<RegoCliCompiler>(), opts);
        var src = """
            package ex

            import future.keywords.if

            default test := true

            # METADATA
            # entrypoint: true
            test_entrypoint if {
                true
            }
            """;

        var result = await compiler.CheckSourceAsync(
            src,
            new() { Strict = true, Format = CheckOutputFormat.Json },
            TestContext.Current.CancellationToken
            );

        output.WriteLine(result.Output ?? string.Empty);

        Assert.True(result.Success);
        Assert.Equal(0, result.ExitCode);
    }

    [Fact]
    public async Task MergeCapabilities()
    {
        var opts = new RegoCliCompilerOptions
        {
            PreserveBuildArtifacts = false,
        };

        var compiler = new RegoCliCompiler(_loggerFactory.CreateLogger<RegoCliCompiler>(), opts);

        var result = await compiler.CheckBundleAsync(
            Path.Combine("TestData", "capabilities"),
            new()
            {
                CapabilitiesFilePath = Path.Combine("TestData", "capabilities", "capabilities.json"),
                CapabilitiesVersion = Utils.DefaultCapabilities,
            },
            TestContext.Current.CancellationToken
            );

        Assert.True(result.Success);
        Assert.Equal(0, result.ExitCode);
    }

    [Fact]
    public async Task CheckBundleFromBundle()
    {
        var opts = new RegoCliCompilerOptions
        {
            PreserveBuildArtifacts = false,
        };

        var compiler = new RegoCliCompiler(_loggerFactory.CreateLogger<RegoCliCompiler>(), opts);

        var result = await compiler.CheckBundleAsync(
            Path.Combine("TestData", "src.bundle.tar.gz"),
            new()
            {
                CapabilitiesFilePath = Path.Combine("TestData", "capabilities", "capabilities.json"),
                CapabilitiesVersion = Utils.DefaultCapabilities,
                RegoVersion = RegoVersion.V0,
            },
            TestContext.Current.CancellationToken
            );

        Assert.True(result.Success);
        Assert.Equal(0, result.ExitCode);
    }

    [Fact]
    public async Task CheckBundleStream()
    {
        var opts = new RegoCliCompilerOptions
        {
            PreserveBuildArtifacts = false,
        };

        var compiler = new RegoCliCompiler(_loggerFactory.CreateLogger<RegoCliCompiler>(), opts);
        await using var fs = new FileStream(Path.Combine("TestData", "src.bundle.tar.gz"), FileMode.Open);

        var result = await compiler.CheckBundleAsync(
            fs,
            new()
            {
                CapabilitiesFilePath = Path.Combine("TestData", "capabilities", "capabilities.json"),
                CapabilitiesVersion = Utils.DefaultCapabilities,
                RegoVersion = RegoVersion.V0,
            },
            TestContext.Current.CancellationToken
            );

        Assert.True(result.Success);
        Assert.Equal(0, result.ExitCode);
    }

    private const string BadPolicy = """
        package bad

        x := undefined_function(1)
        """;

    private const string GoodPolicy = """
        package good

        x := 1
        """;

    [Theory]
    [InlineData(BadPolicy, false)]
    [InlineData(GoodPolicy, true)]
    public async Task CheckStream(string policy, bool expected)
    {
        var compiler = new RegoCliCompiler(_loggerFactory.CreateLogger<RegoCliCompiler>());

        using var bundle = new MemoryStream();

        await using (var bw = new BundleWriter(bundle))
            bw.WriteEntry(policy, "policy.rego");

        using var source = new MemoryStream(Encoding.UTF8.GetBytes(policy));

        CheckResult[] results =
        [
            await compiler.CheckBundleAsync(Rewind(bundle), new(), TestContext.Current.CancellationToken),
            await compiler.CheckAsync(Rewind(bundle), new(), TestContext.Current.CancellationToken),
            await compiler.CheckAsync(source, new(), TestContext.Current.CancellationToken),
        ];

        Assert.All(results, p => Assert.Equal(expected, p.Success));

        if (!expected)
            Assert.All(results, p => Assert.Contains("undefined_function", p.Output));

        static Stream Rewind(Stream stream)
        {
            stream.Seek(0, SeekOrigin.Begin);
            return stream;
        }
    }

    [Fact]
    public async Task PathWithSpaces()
    {
        var root = Directory.CreateTempSubdirectory("opa tests ");

        try
        {
            var policyPath = Path.Combine(root.FullName, "policy.rego");
            await File.WriteAllTextAsync(policyPath, GoodPolicy, TestContext.Current.CancellationToken);

            var schemas = root.CreateSubdirectory("my schemas");
            await File.WriteAllTextAsync(
                Path.Combine(schemas.FullName, "input.json"),
                """{"type": "object"}""",
                TestContext.Current.CancellationToken
                );

            var compiler = new RegoCliCompiler(_loggerFactory.CreateLogger<RegoCliCompiler>());

            var result = await compiler.CheckFileAsync(
                policyPath,
                new() { Schema = schemas.FullName },
                TestContext.Current.CancellationToken
                );

            Assert.True(result.Success, result.Output);
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public void RelativeSchemaPath()
    {
        var args = new OpaCliCheckArgs(new() { Schema = "schemas" }) { SourcePath = "policy.rego" };
        var expected = new CliArguments().Option("--schema", Path.GetFullPath("schemas")).ToString();

        Assert.Contains(expected, args.ToString());
    }

    [Fact]
    public async Task NonAsciiOutput()
    {
        var root = Directory.CreateTempSubdirectory("політика");

        try
        {
            var policyPath = Path.Combine(root.FullName, "policy.rego");
            await File.WriteAllTextAsync(policyPath, BadPolicy, TestContext.Current.CancellationToken);

            var compiler = new RegoCliCompiler(_loggerFactory.CreateLogger<RegoCliCompiler>());
            var result = await compiler.CheckFileAsync(policyPath, new(), TestContext.Current.CancellationToken);

            Assert.False(result.Success);
            Assert.Contains("політика", result.Output);
        }
        finally
        {
            root.Delete(true);
        }
    }
}
