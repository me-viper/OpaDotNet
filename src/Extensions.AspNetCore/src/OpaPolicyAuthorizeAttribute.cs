namespace OpaDotNet.Extensions.AspNetCore;

/// <summary>
/// Requires the OPA policy to allow access to the class or method the attribute is applied to.
/// </summary>
[PublicAPI]
public class OpaPolicyAuthorizeAttribute : AuthorizeAttribute
{
    internal const string PolicyPrefix = "Opa";

    /// <summary>
    /// Creates new instance of <see cref="OpaPolicyAuthorizeAttribute"/>.
    /// </summary>
    /// <param name="module">Policy package. Nested packages are separated by <c>/</c>.</param>
    /// <param name="rule">
    /// Rule to evaluate. If <c>null</c> or empty, <paramref name="module"/> is used as the whole entrypoint.
    /// </param>
    public OpaPolicyAuthorizeAttribute(string module, string? rule)
    {
        ArgumentException.ThrowIfNullOrEmpty(module);

        Policy = string.IsNullOrEmpty(rule) ? $"{PolicyPrefix}/{module}" : $"{PolicyPrefix}/{module}/{rule}";
    }
}