using OpaDotNet.Compilation.Abstractions;
using OpaDotNet.InternalTesting;
using OpaDotNet.Wasm;

namespace OpaDotNet.Extensions.AspNetCore.Tests;

public class MutableOpaEvaluatorFactoryTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task UpdateWaitsForRunningEvaluatorCreation()
    {
        var ct = TestContext.Current.CancellationToken;
        var cache = Directory.CreateTempSubdirectory();

        try
        {
            using var bundle = new MemoryStream();

            await using (var compiled = await new TestingCompiler().CompileSourceAsync(
                "package test\n\n# METADATA\n# entrypoint: true\nallow := true",
                new(),
                ct
                ))
            {
                await compiled.CopyToAsync(bundle, ct);
            }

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