using Microsoft.Extensions.DependencyInjection;

namespace OpaDotNet.Extensions.AspNetCore;

/// <summary>
/// Configures OPA authorization.
/// </summary>
public interface IOpaAuthorizationBuilder
{
    /// <summary>
    /// Application services.
    /// </summary>
    IServiceCollection Services { get; }
}