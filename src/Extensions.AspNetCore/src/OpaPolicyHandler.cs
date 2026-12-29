using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using OpaDotNet.Extensions.AspNetCore.Telemetry;

namespace OpaDotNet.Extensions.AspNetCore;

/// <summary>
/// Evaluates OPA policies against the current HTTP request.
/// </summary>
[PublicAPI]
public class OpaPolicyHandler : AuthorizationHandler<OpaPolicyRequirement>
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
    /// OPA authorization options.
    /// </summary>
    protected IOptions<OpaAuthorizationOptions> Options { get; }

    /// <summary>
    /// Creates new instance of <see cref="OpaPolicyHandler"/>.
    /// </summary>
    /// <param name="service">Service which evaluates policies.</param>
    /// <param name="options">OPA authorization options.</param>
    /// <param name="logger">Logger.</param>
    public OpaPolicyHandler(
        IOpaPolicyService service,
        IOptions<OpaAuthorizationOptions> options,
        ILogger<OpaPolicyHandler> logger)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        Service = service;
        Options = options;
        Logger = logger;
    }

    /// <summary>
    /// Evaluates the policy and marks the requirement as succeeded if the policy allows the request.
    /// </summary>
    /// <param name="context">Authorization context.</param>
    /// <param name="requirement">OPA policy requirement.</param>
    /// <param name="resource">Policy input built from the HTTP request.</param>
    protected virtual async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        OpaPolicyRequirement requirement,
        IHttpRequestPolicyInput resource)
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

    /// <inheritdoc />
    /// <remarks>
    /// Does nothing if the resource is not an HTTP request. Evaluation errors are logged, and the requirement is not met.
    /// </remarks>
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        OpaPolicyRequirement requirement)
    {
        using var scope = Logger.BeginScope("Entrypoint {Entrypoint}", requirement.Entrypoint);

        try
        {
            HttpRequest request;

            if (context.Resource is HttpContext httpContext)
                request = httpContext.Request;
            else
            {
                if (context.Resource is not HttpRequest rq)
                    return;

                request = rq;
            }

            var input = IHttpRequestPolicyInput.Build(
                request,
                Options.Value.AllowedHeaders,
                Options.Value.IncludeClaimsInHttpRequest ? context.User.Claims : null
                );

            await HandleRequirementAsync(context, requirement, input).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.PolicyFailed(ex);
            OpaEventSource.Log.PolicyFailed(requirement.Entrypoint);
        }
    }
}