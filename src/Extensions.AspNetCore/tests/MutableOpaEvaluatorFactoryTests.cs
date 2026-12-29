using OpaDotNet.Compilation.Abstractions;
using OpaDotNet.InternalTesting;
using OpaDotNet.Wasm;

namespace OpaDotNet.Extensions.AspNetCore.Tests;

public class MutableOpaEvaluatorFactoryTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static async Task<MemoryStream> CompileBundleAsync(CancellationToken cancellationToken)
    {
        var result = new MemoryStream();

        await using var compiled = await new TestingCompiler().CompileSourceAsync(
            "package test\n\n# METADATA\n# entrypoint: true\nallow := true",
            new(),
            cancellationToken
            );

        await compiled.CopyToAsync(result, cancellationToken);
        result.Position = 0;

        return result;
    }

    [Fact]
    public async Task DisposedFactoryCanNotBeUsed()
    {
        var cache = Directory.CreateTempSubdirectory();

        try
        {
            using var bundle = await CompileBundleAsync(TestContext.Current.CancellationToken);
            var options = new WasmPolicyEngineOptions { CachePath = cache.FullName };

            var factory = new MutableOpaEvaluatorFactory();
            factory.UpdatePolicy(bundle, options);

            // Factory is disposed by both the policy source and the DI container.
            factory.Dispose();
            factory.Dispose();

            bundle.Position = 0;
            Assert.Throws<ObjectDisposedException>(() => factory.UpdatePolicy(bundle, options));
            Assert.Throws<ObjectDisposedException>(() => factory.Create());
            Assert.Empty(cache.GetDirectories());
        }
        finally
        {
            cache.Delete(true);
        }
    }

    [Fact]
    public async Task UpdateWaitsForRunningEvaluatorCreation()
    {
        var ct = TestContext.Current.CancellationToken;
        var cache = Directory.CreateTempSubdirectory();

        try
        {
            using var bundle = await CompileBundleAsync(ct);

            using var started = new ManualResetEventSlim();
            using var gate = new ManualResetEventSlim();

            // Built-ins are configured in the middle of evaluator creation.
            var blockingOptions = new WasmPolicyEngineOptions { CachePath = cache.FullName };
            blockingOptions.ConfigureBuiltins(_ =>
                {
                    started.Set();
                    Assert.True(gate.Wait(Timeout));
                }
                );

            using (var factory = new MutableOpaEvaluatorFactory())
            {
                bundle.Position = 0;
                factory.UpdatePolicy(bundle, blockingOptions);

                var create = Task.Run(factory.Create, ct);
                Assert.True(started.Wait(Timeout, ct));

                bundle.Position = 0;
                var update = Task.Run(
                    () => factory.UpdatePolicy(bundle, new() { CachePath = cache.FullName }),
                    ct
                    );

                // Old policy must be kept while evaluator is being created from it.
                await Task.Delay(500, ct);
                Assert.False(update.IsCompleted);
                Assert.Equal(2, cache.GetDirectories().Length);

                gate.Set();

                using var evaluator = await create.WaitAsync(Timeout, ct);
                await update.WaitAsync(Timeout, ct);
                Assert.Single(cache.GetDirectories());
            }

            Assert.Empty(cache.GetDirectories());
        }
        finally
        {
            cache.Delete(true);
        }
    }
}