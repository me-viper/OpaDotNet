using System.Text;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using OpaDotNet.Compilation.Abstractions;
using OpaDotNet.Compilation.Cli;
using OpaDotNet.Compilation.Tests.Common;
using OpaDotNet.InternalTesting;

namespace OpaDotNet.Compilation.Tests;

[UsedImplicitly]
[Trait(Utils.CompilerTrait, Utils.CliCompilerTrait)]
public class CliCompilerTests : CompilerTests<RegoCliCompiler>
{
    public CliCompilerTests(ITestOutputHelper output) : base(output)
    {
    }

    protected override string BaseOutputPath => "cli";

    protected override RegoCliCompiler CreateCompiler(ILoggerFactory? loggerFactory = null) => TestingCompiler.CreateCliCompiler(loggerFactory);

    [Fact]
    public async Task OpaCliNotFound()
    {
        var opts = new RegoCliCompilerOptions
        {
            OpaToolPath = "./somewhere",
            ExtraArguments = "--debug",
        };

        var compiler = new RegoCliCompiler(NullLogger<RegoCliCompiler>.Instance, opts);

        _ = await Assert.ThrowsAsync<RegoCompilationException>(
            () => compiler.CompileFileAsync("fail.rego", new(), TestContext.Current.CancellationToken)
            );
    }

    [Fact]
    public async Task PreserveBuildArtifacts()
    {
        var di = new DirectoryInfo("buildArtifacts");

        if (di.Exists)
            di.Delete(true);

        di.Create();

        var opts = new RegoCliCompilerOptions
        {
            PreserveBuildArtifacts = true,
        };

        var compiler = new RegoCliCompiler(
            LoggerFactory.CreateLogger<RegoCliCompiler>(), opts
            );

        var policy = await compiler.CompileBundleAsync(
            Path.Combine("TestData", "capabilities"),
            new()
            {
                CapabilitiesVersion = DefaultCaps,
                OutputPath = di.FullName,
                Entrypoints = ["capabilities/f"],
                CapabilitiesFilePath = Path.Combine("TestData", "capabilities", "capabilities.json"),
                DisablePrintStatements = true,
            },
            TestContext.Current.CancellationToken
            );

        Assert.IsType<FileStream>(policy);

        await policy.DisposeAsync();

        Assert.True(Directory.Exists(di.FullName));

        var files = Directory.GetFiles(di.FullName);

        Assert.Equal(2, files.Length);
        Assert.Contains(files, p => p.EndsWith("tar.gz"));
        Assert.Contains(files, p => p.EndsWith("json"));
    }

    private static async Task<DirectoryInfo> CreateSourceAsync()
    {
        var result = Directory.CreateTempSubdirectory("opa tests ");

        await File.WriteAllTextAsync(
            Path.Combine(result.FullName, "policy.rego"),
            TestHelpers.SimplePolicySource,
            TestContext.Current.CancellationToken
            );

        return result;
    }

    private static Task<byte[]> ReadCapabilitiesAsync() => File.ReadAllBytesAsync(
        Path.Combine("TestData", "capabilities", "capabilities.json"),
        TestContext.Current.CancellationToken
        );

    [Fact]
    public async Task TrailingDirectorySeparator()
    {
        var compiler = CreateCompiler(LoggerFactory);

        await using var policy = await compiler.CompileBundleAsync(
            Path.Combine("TestData", "compile-bundle", "example") + "/",
            new() { Entrypoints = ["test1/hello"] },
            TestContext.Current.CancellationToken
            );

        AssertBundle.IsValid(policy);
    }

    [Fact]
    public async Task CapabilitiesAreNotLoadedAsData()
    {
        var source = await CreateSourceAsync();

        try
        {
            var compiler = CreateCompiler(LoggerFactory);

            await using var policy = await compiler.CompileFileAsync(
                source.FullName,
                new()
                {
                    Entrypoints = TestHelpers.SimplePolicyEntrypoints,
                    CapabilitiesBytes = await ReadCapabilitiesAsync(),
                    CapabilitiesVersion = DefaultCaps,
                },
                TestContext.Current.CancellationToken
                );

            var data = TarGzHelper.ReadBundle(policy).Data;

            Assert.DoesNotContain("builtins", Encoding.UTF8.GetString(data.Span));
            Assert.Equal("policy.rego", Assert.Single(source.GetFileSystemInfos()).Name);
        }
        finally
        {
            source.Delete(true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CapabilitiesCleanup(bool validCapabilities)
    {
        var source = await CreateSourceAsync();
        var output = Directory.CreateTempSubdirectory();

        try
        {
            var compiler = CreateCompiler(LoggerFactory);

            var opts = new CompilationParameters
            {
                Entrypoints = TestHelpers.SimplePolicyEntrypoints,
                CapabilitiesBytes = validCapabilities ? await ReadCapabilitiesAsync() : "bad"u8.ToArray(),
                CapabilitiesVersion = DefaultCaps,
                OutputPath = output.FullName,
            };

            if (validCapabilities)
            {
                await using var policy = await compiler.CompileBundleAsync(
                    source.FullName,
                    opts,
                    TestContext.Current.CancellationToken
                    );
            }
            else
            {
                await Assert.ThrowsAsync<RegoCompilationException>(
                    () => compiler.CompileBundleAsync(source.FullName, opts, TestContext.Current.CancellationToken)
                    );
            }

            Assert.Empty(output.GetFileSystemInfos());
        }
        finally
        {
            source.Delete(true);
            output.Delete(true);
        }
    }

    [Fact]
    public async Task UserCapabilitiesFileIsNotDeleted()
    {
        var source = await CreateSourceAsync();

        try
        {
            var caps = new FileInfo(Path.Combine(source.FullName, "caps.json"));
            await File.WriteAllBytesAsync(caps.FullName, await ReadCapabilitiesAsync(), TestContext.Current.CancellationToken);
            caps.Attributes |= FileAttributes.Temporary;

            var compiler = CreateCompiler(LoggerFactory);

            await using var policy = await compiler.CompileBundleAsync(
                source.FullName,
                new()
                {
                    Entrypoints = TestHelpers.SimplePolicyEntrypoints,
                    CapabilitiesFilePath = caps.FullName,
                    CapabilitiesVersion = DefaultCaps,
                },
                TestContext.Current.CancellationToken
                );

            Assert.True(File.Exists(caps.FullName));
        }
        finally
        {
            source.Delete(true);
        }
    }

    [Fact]
    public async Task Cancellation()
    {
        var compiler = CreateCompiler(LoggerFactory);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromMilliseconds(1));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => compiler.CompileSourceAsync(TestHelpers.SimplePolicySource, new(), cts.Token)
            );
    }

    [Fact]
    public async Task Timeout()
    {
        var compiler = TestingCompiler.CreateCliCompiler(LoggerFactory, new() { Timeout = TimeSpan.FromMilliseconds(1) });

        var ex = await Assert.ThrowsAsync<RegoCompilationException>(
            () => compiler.CompileSourceAsync(TestHelpers.SimplePolicySource, new(), TestContext.Current.CancellationToken)
            );

        Assert.Contains("timeout", ex.Message);
    }

    [Theory]
    [InlineData("", "\"\"")]
    [InlineData("a b", "\"a b\"")]
    [InlineData(@"c:\a b\", @"""c:\a b\\""")]
    [InlineData(@"a\""b", @"""a\\\""b""")]
    public void ArgumentQuoting(string value, string expected)
        => Assert.Equal(expected, new CliArguments().Value(value).ToString());
}
