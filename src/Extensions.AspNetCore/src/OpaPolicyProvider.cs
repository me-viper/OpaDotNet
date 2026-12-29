using Microsoft.Extensions.Options;

namespace OpaDotNet.Extensions.AspNetCore;

/// <summary>
/// Builds authorization policies for names in the <c>Opa/[entrypoint]</c> format. Other names are passed to the default provider.
/// </summary>
[PublicAPI]
public class OpaPolicyProvider : IAuthorizationPolicyProvider
{
    private readonly IAuthorizationPolicyProvider _default;

    private readonly IReadOnlySet<string> _authenticationSchemes;

    /// <summary>
    /// Creates new instance of <see cref="OpaPolicyProvider"/> which falls back to
    /// <see cref="DefaultAuthorizationPolicyProvider"/>.
    /// </summary>
    /// <param name="options">Authorization options.</param>
    /// <param name="opaOptions">OPA authorization options.</param>
    public OpaPolicyProvider(IOptions<AuthorizationOptions> options, IOptions<OpaAuthorizationOptions> opaOptions)
        : this(options, opaOptions, new DefaultAuthorizationPolicyProvider(options))
    {
    }

    /// <summary>
    /// Creates new instance of <see cref="OpaPolicyProvider"/>.
    /// </summary>
    /// <param name="options">Authorization options.</param>
    /// <param name="opaOptions">OPA authorization options.</param>
    /// <param name="defaultProvider">Provider of the policies which are not OPA policies.</param>
    public OpaPolicyProvider(
        IOptions<AuthorizationOptions> options,
        IOptions<OpaAuthorizationOptions> opaOptions,
        IAuthorizationPolicyProvider defaultProvider)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(defaultProvider);

        _authenticationSchemes = opaOptions.Value.AuthenticationSchemes;
        _default = defaultProvider;
    }

    /// <inheritdoc />
    public Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (!OpaPolicyRequirement.TryParse(policyName, out var opr))
            return _default.GetPolicyAsync(policyName);

        var policy = new AuthorizationPolicyBuilder(_authenticationSchemes.ToArray());

        policy.AddRequirements(opr);
        return Task.FromResult<AuthorizationPolicy?>(policy.Build());
    }

    /// <inheritdoc />
    [ExcludeFromCodeCoverage]
    public Task<AuthorizationPolicy> GetDefaultPolicyAsync()
    {
        return _default.GetDefaultPolicyAsync();
    }

    /// <inheritdoc />
    [ExcludeFromCodeCoverage]
    public Task<AuthorizationPolicy?> GetFallbackPolicyAsync()
    {
        return _default.GetFallbackPolicyAsync();
    }
}