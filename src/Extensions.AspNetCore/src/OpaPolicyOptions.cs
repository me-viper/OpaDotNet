namespace OpaDotNet.Extensions.AspNetCore;

/// <summary>
/// Policies defined in the configuration. Keys are policy names, which must be unique.
/// </summary>
public class OpaPolicyOptions : Dictionary<string, OpaPolicyDefinitionOptions>;