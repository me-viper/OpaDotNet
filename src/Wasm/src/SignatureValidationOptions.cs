using OpaDotNet.Wasm.Validation;

namespace OpaDotNet.Wasm;

/// <summary>
/// Contains members that affect OPA bundle signature validation.
/// </summary>
[PublicAPI]
public class SignatureValidationOptions
{
    /// <summary>
    /// Defines validation to perform.
    /// </summary>
    public SignatureValidationType Validation { get; init; }

    /// <summary>
    /// File names to exclude during bundle verification.
    /// </summary>
    /// <remarks>
    /// Supports the same patterns as OPA: <c>*</c>, <c>?</c>, <c>[a-z]</c> and <c>[^a-z]</c>. Except for the character
    /// classes, patterns don't match <c>/</c>.
    /// </remarks>
    public IReadOnlySet<string> ExcludeFiles { get; init; } = new HashSet<string>();

    /// <summary>
    /// Name of the signing algorithm (default "RS256").
    /// </summary>
    public string SigningAlgorithm { get; init; } = "RS256";

    /// <summary>
    /// Scope to use for bundle signature verification.
    /// </summary>
    /// <remarks>
    /// Must be the same as the scope of the signature. If not specified, signatures with a scope are rejected.
    /// </remarks>
    public string? Scope { get; init; }

    /// <summary>
    /// Secret (HMAC) or contents of the PEM file containing the public key (RSA and ECDSA).
    /// </summary>
    public string? VerificationKey { get; init; }

    /// <summary>
    /// Path to the file containing the secret (HMAC) or the PEM encoded public key (RSA and ECDSA).
    /// </summary>
    /// <remarks>
    /// Ignored if <see cref="VerificationKey"/> specified.
    /// </remarks>
    public string? VerificationKeyPath { get; init; }

    /// <summary>
    /// Name assigned to the verification key used for bundle verification (default "default").
    /// </summary>
    public string VerificationKeyId { get; init; } = "default";

    internal bool HasVerificationKey
        => !string.IsNullOrWhiteSpace(VerificationKey) || !string.IsNullOrWhiteSpace(VerificationKeyPath);

    /// <summary>
    /// Bundle signing verification logic implementation.
    /// </summary>
    internal IBundleSignatureValidator Validator { get; init; } = new DefaultBundleSignatureValidator();
}