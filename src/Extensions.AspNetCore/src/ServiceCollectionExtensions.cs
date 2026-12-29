using System.Text.Json;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using OpaDotNet.Compilation.Abstractions;
using OpaDotNet.Wasm;
using OpaDotNet.Wasm.Builtins;

namespace OpaDotNet.Extensions.AspNetCore;

/// <summary>
/// Extension methods which register OPA authorization.
/// </summary>
[PublicAPI]
[ExcludeFromCodeCoverage]
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Configures JSON serialization of policy inputs and results.
    /// </summary>
    /// <param name="builder">OPA authorization builder.</param>
    /// <param name="jsonOptions">Changes <see cref="WasmPolicyEngineOptions.SerializationOptions"/>.</param>
    /// <returns>The same builder, so calls can be chained.</returns>
    public static IOpaAuthorizationBuilder AddJsonOptions(
        this IOpaAuthorizationBuilder builder,
        Action<JsonSerializerOptions> jsonOptions)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(jsonOptions);

        builder.Services
            .AddOptions<OpaAuthorizationOptions>()
            .PostConfigure(p => { jsonOptions.Invoke(p.EngineOptions.SerializationOptions); });

        return builder;
    }

    /// <summary>
    /// Configures OPA authorization options.
    /// </summary>
    /// <param name="builder">OPA authorization builder.</param>
    /// <param name="configuration">Changes the options.</param>
    /// <returns>The same builder, so calls can be chained.</returns>
    public static IOpaAuthorizationBuilder AddConfiguration(
        this IOpaAuthorizationBuilder builder,
        Action<OpaAuthorizationOptions> configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);

        builder.Services.Configure(configuration);

        return builder;
    }

    /// <summary>
    /// Binds OPA authorization options to the configuration.
    /// </summary>
    /// <param name="builder">OPA authorization builder.</param>
    /// <param name="configuration">Configuration section with <see cref="OpaAuthorizationOptions"/>.</param>
    /// <returns>The same builder, so calls can be chained.</returns>
    public static IOpaAuthorizationBuilder AddConfiguration(
        this IOpaAuthorizationBuilder builder,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);

        builder.Services.Configure<OpaAuthorizationOptions>(configuration);

        return builder;
    }

    /// <summary>
    /// Registers custom built-ins. If <typeparamref name="T"/> implements <see cref="ICapabilitiesProvider"/>
    /// its capabilities are registered too.
    /// </summary>
    /// <param name="builder">OPA authorization builder.</param>
    /// <typeparam name="T">Type which implements the built-ins.</typeparam>
    /// <returns>The same builder, so calls can be chained.</returns>
    public static IOpaAuthorizationBuilder AddCustomBuiltins<T>(this IOpaAuthorizationBuilder builder)
        where T : class, IOpaCustomBuiltins
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddTransient<IOpaCustomBuiltins, T>();

        if (typeof(T).IsAssignableTo(typeof(ICapabilitiesProvider)))
            builder.Services.TryAddEnumerable(ServiceDescriptor.Transient(typeof(ICapabilitiesProvider), typeof(T)));

        return builder;
    }

    /// <summary>
    /// Registers custom built-ins with a separate capabilities provider.
    /// </summary>
    /// <param name="builder">OPA authorization builder.</param>
    /// <typeparam name="TBuiltins">Type which implements the built-ins.</typeparam>
    /// <typeparam name="TCapabilities">Type which provides capabilities describing the built-ins.</typeparam>
    /// <returns>The same builder, so calls can be chained.</returns>
    public static IOpaAuthorizationBuilder AddCustomBuiltins<TBuiltins, TCapabilities>(this IOpaAuthorizationBuilder builder)
        where TBuiltins : class, IOpaCustomBuiltins
        where TCapabilities : class, ICapabilitiesProvider
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddTransient<IOpaCustomBuiltins, TBuiltins>();
        builder.Services.AddTransient<ICapabilitiesProvider, TCapabilities>();

        return builder;
    }

    /// <summary>
    /// Registers Rego compiler. Does nothing if a compiler is already registered.
    /// </summary>
    /// <param name="builder">OPA authorization builder.</param>
    /// <typeparam name="T">Type of the compiler.</typeparam>
    /// <returns>The same builder, so calls can be chained.</returns>
    public static IOpaAuthorizationBuilder AddCompiler<T>(
        this IOpaAuthorizationBuilder builder)
        where T : class, IRegoCompiler
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.TryAddSingleton<IRegoCompiler, T>();

        return builder;
    }

    /// <summary>
    /// Registers Rego compiler. Does nothing if a compiler is already registered.
    /// </summary>
    /// <param name="builder">OPA authorization builder.</param>
    /// <param name="buildCompiler">Creates the compiler.</param>
    /// <typeparam name="T">Type of the compiler.</typeparam>
    /// <returns>The same builder, so calls can be chained.</returns>
    public static IOpaAuthorizationBuilder AddCompiler<T>(
        this IOpaAuthorizationBuilder builder,
        Func<IServiceProvider, T> buildCompiler)
        where T : class, IRegoCompiler
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.TryAddSingleton<IRegoCompiler>(buildCompiler);

        return builder;
    }

    /// <summary>
    /// Registers <see cref="ConfigurationPolicySource"/> with policies from the configuration.
    /// </summary>
    /// <param name="builder">OPA authorization builder.</param>
    /// <param name="configuration">Configuration section with <see cref="OpaPolicyOptions"/>.</param>
    /// <returns>The same builder, so calls can be chained.</returns>
    public static IOpaAuthorizationBuilder AddConfigurationPolicySource(
        this IOpaAuthorizationBuilder builder,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);

        builder.Services.Configure<OpaPolicyOptions>(configuration);
        builder.AddPolicySource<ConfigurationPolicySource>();

        return builder;
    }

    /// <summary>
    /// Registers <see cref="ConfigurationPolicySource"/> with policies defined in code.
    /// </summary>
    /// <param name="builder">OPA authorization builder.</param>
    /// <param name="configuration">Adds policy definitions.</param>
    /// <returns>The same builder, so calls can be chained.</returns>
    public static IOpaAuthorizationBuilder AddConfigurationPolicySource(
        this IOpaAuthorizationBuilder builder,
        Action<OpaPolicyOptions> configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);

        builder.Services.Configure(configuration);
        builder.AddPolicySource<ConfigurationPolicySource>();

        return builder;
    }

    /// <summary>
    /// Registers <see cref="FileSystemPolicySource"/>.
    /// </summary>
    /// <param name="builder">OPA authorization builder.</param>
    /// <returns>The same builder, so calls can be chained.</returns>
    public static IOpaAuthorizationBuilder AddFileSystemPolicySource(this IOpaAuthorizationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddPolicySource<FileSystemPolicySource>();

        return builder;
    }

    /// <summary>
    /// Registers policy source. If another one is already registered, it stays in use.
    /// </summary>
    /// <param name="builder">OPA authorization builder.</param>
    /// <param name="buildPolicySource">Creates the policy source. If <c>null</c>, it's created by the service provider.</param>
    /// <typeparam name="T">Type of the policy source.</typeparam>
    /// <returns>The same builder, so calls can be chained.</returns>
    public static IOpaAuthorizationBuilder AddPolicySource<T>(
        this IOpaAuthorizationBuilder builder,
        Func<IServiceProvider, T>? buildPolicySource = null) where T : class, IOpaPolicySource
    {
        ArgumentNullException.ThrowIfNull(builder);

        if (buildPolicySource == null)
            builder.Services.TryAddSingleton<IOpaPolicySource, T>();
        else
            builder.Services.TryAddSingleton<IOpaPolicySource>(buildPolicySource);

        builder.Services.AddHostedService(p => p.GetRequiredService<IOpaPolicySource>());

        return builder;
    }

    /// <summary>
    /// Registers services required for OPA authorization.
    /// </summary>
    /// <param name="services">Application services.</param>
    /// <param name="configure">Configures policy source, compiler and options.</param>
    /// <returns>The same service collection, so calls can be chained.</returns>
    public static IServiceCollection AddOpaAuthorization(
        this IServiceCollection services,
        Action<IOpaAuthorizationBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var builder = new OpaAuthorizationBuilder(services);
        configure(builder);

        services.AddOpaAuthorization(builder);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(NopCompiler.Instance);
        services.TryAddSingleton<IBundleCompiler, BundleCompiler>();
        services.TryAddTransient<IOpaImportsAbi, CoreImportsAbi>();
        services.AddTransient<IConfigureOptions<OpaAuthorizationOptions>, ConfigureOpaAuthorizationOptions>();
        services.AddTransient<IMutableOpaEvaluatorFactory, MutableOpaEvaluatorFactory>();

        return services;
    }

    private static IServiceCollection AddOpaAuthorization(this IServiceCollection services, OpaAuthorizationBuilder builder)
    {
        services.AddOptions();
        services.TryAddSingleton<OpaEvaluatorPoolProvider>();
        services.TryAddSingleton<IAuthorizationPolicyProvider>(p => new OpaPolicyProvider(
                p.GetRequiredService<IOptions<AuthorizationOptions>>(),
                p.GetRequiredService<IOptions<OpaAuthorizationOptions>>()
                )
            );
        services.TryAddSingleton<IAuthorizationHandler, OpaPolicyHandler>();
        services.TryAddSingleton<IOpaPolicyService, PooledOpaPolicyService>();

        return services;
    }
}