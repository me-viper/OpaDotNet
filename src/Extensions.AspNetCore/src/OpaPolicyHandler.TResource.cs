using OpaDotNet.Extensions.AspNetCore.Telemetry;

namespace OpaDotNet.Extensions.AspNetCore;

/// <summary>
/// Evaluates OPA policies against a custom resource. Must be registered as <see cref="IAuthorizationHandler"/>.
/// </summary>
/// <typeparam name="TResource">Type of the resource passed to the policy as <c>input</c>.</typeparam>
[PublicAPI]
public class OpaPolicyHandler<TResource> : AuthorizationHandler<OpaPolicyRequirement, TResource>
{
    /// <summary>
    /// Service which evaluates policies.
    /// </summary>
    protected IOpaPolicyService Service { get; }

    /// <summary>
    /// Logger.
    /// </summary>
    protected ILogger Logger { get; }

    /// <summary>
    /// Creates new instance of <see cref="OpaPolicyHandler{TResource}"/>.
    /// </summary>
    /// <param name="service">Service which evaluates policies.</param>
    /// <param name="logger">Logger.</param>
    public OpaPolicyHandler(IOpaPolicyService service, ILogger<OpaPolicyHandler<TResource>> logger)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(logger);

        Service = service;
        Logger = logger;
    }

    /// <inheritdoc />
    /// <remarks>Evaluation errors are logged, and the requirement is not met.</remarks>
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        OpaPolicyRequirement requirement,
        TResource resource)
    {
        using var scope = Logger.BeginScope("Entrypoint {Entrypoint}", requirement.Entrypoint);

        try
        {
            Logger.PolicyEvaluating();
            var result = await Service.EvaluatePredicate(resource, requirement.Entrypoint).ConfigureAwait(false);

            if (!result)
            {
                Logger.PolicyDenied();
                OpaEventSource.Log.PolicyDenied(requirement.Entrypoint);
            }
            else
            {
                Logger.PolicyAllowed();
                OpaEventSource.Log.PolicyAllowed(requirement.Entrypoint);

                context.Succeed(requirement);
            }
        }
        catch (Exception ex)
        {
            Logger.PolicyFailed(ex);
            OpaEventSource.Log.PolicyFailed(requirement.Entrypoint);
        }
    }
}