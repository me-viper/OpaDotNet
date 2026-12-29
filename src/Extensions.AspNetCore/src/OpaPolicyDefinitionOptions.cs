using Microsoft.Extensions.Configuration;

namespace OpaDotNet.Extensions.AspNetCore;

/// <summary>
/// Policy defined in the configuration.
/// </summary>
[UsedImplicitly]
public record OpaPolicyDefinitionOptions
{
    /// <summary>
    /// Directory of the policy and its data in the bundle, e.g. <c>az/admin</c>.
    /// </summary>
    [UsedImplicitly]
    public string? Package { get; set; }

    /// <summary>
    /// External data in JSON format. Configuration key is <c>data.json</c>.
    /// </summary>
    [UsedImplicitly]
    [ConfigurationKeyName("data.json")]
    public string? DataJson { get; set; }

    /// <summary>
    /// External data in YAML format. Configuration key is <c>data.yaml</c>.
    /// </summary>
    [UsedImplicitly]
    [ConfigurationKeyName("data.yaml")]
    public string? DataYaml { get; set; }

    /// <summary>
    /// Rego source code of the policy.
    /// </summary>
    [UsedImplicitly]
    public string? Source { get; set; }
}