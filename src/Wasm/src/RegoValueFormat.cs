namespace OpaDotNet.Wasm;

/// <summary>
/// Format of the evaluation result, passed to <c>opa_eval</c>.
/// </summary>
internal enum RegoValueFormat
{
    /// <summary>
    /// JSON
    /// </summary>
    Json,

    /// <summary>
    /// Serialized Rego values.
    /// </summary>
    Value,
}