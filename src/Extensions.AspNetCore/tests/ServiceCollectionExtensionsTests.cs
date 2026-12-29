using Microsoft.Extensions.DependencyInjection;

using OpaDotNet.Wasm;

namespace OpaDotNet.Extensions.AspNetCore.Tests;

public class ServiceCollectionExtensionsTests
{
    private sealed class CustomTimeProvider : TimeProvider;

    [Fact]
    public void ResolvesBuiltinsWithoutAuthentication()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOpaAuthorization(_ => { });

        using var provider = services.BuildServiceProvider();

        Assert.IsType<CoreImportsAbi>(provider.GetRequiredService<IOpaImportsAbi>());
        Assert.Same(TimeProvider.System, provider.GetRequiredService<TimeProvider>());
    }

    [Fact]
    public void KeepsCustomTimeProvider()
    {
        var timeProvider = new CustomTimeProvider();

        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(timeProvider);
        services.AddOpaAuthorization(_ => { });

        using var provider = services.BuildServiceProvider();

        Assert.Same(timeProvider, provider.GetRequiredService<TimeProvider>());
    }
}