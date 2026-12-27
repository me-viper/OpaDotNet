namespace OpaDotNet.Wasm;

/// <summary>
/// Signature validation type.
/// </summary>
public enum SignatureValidationType
{
    /// <summary>
    /// If bundle is signed validation is performed.
    /// If bundle is not signed it is rejected when verification key is configured. Otherwise, no validation performed.
    /// </summary>
    Default,

    /// <summary>
    /// Skip signature validation.
    /// </summary>
    Skip,

    /// <summary>
    /// Require signature validation.
    /// </summary>
    Required
}