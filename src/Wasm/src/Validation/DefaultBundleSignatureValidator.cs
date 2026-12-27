using System.Buffers.Text;
using System.Text;

namespace OpaDotNet.Wasm.Validation;

internal class DefaultBundleSignatureValidator : IBundleSignatureValidator
{
    public IReadOnlySet<SignedFile> Validate(BundleSignatures signatures, SignatureValidationOptions options)
    {
        ArgumentNullException.ThrowIfNull(signatures);
        ArgumentNullException.ThrowIfNull(options);

        if (signatures.Signatures is not { Count: 1 })
        {
            throw new BundleSignatureValidationException(
                $"Expected exactly one signature, got {signatures.Signatures?.Count ?? 0}"
                );
        }

        if (!options.HasVerificationKey)
            throw new BundleSignatureValidationException("No token verification key specified");

        try
        {
            var verificationKey = string.IsNullOrWhiteSpace(options.VerificationKey)
                ? File.ReadAllText(options.VerificationKeyPath!)
                : options.VerificationKey;

            return Validate(signatures.Signatures[0], verificationKey, options);
        }
        catch (Exception ex) when (ex is not OpaRuntimeException)
        {
            throw new BundleSignatureValidationException("Token validation failed", ex);
        }
    }

    private static HashSet<SignedFile> Validate(string token, string verificationKey, SignatureValidationOptions options)
    {
        var parts = token.Split('.');

        if (parts.Length != 3)
            throw new BundleSignatureValidationException("Signature is not a valid JWT token");

        ValidateHeader(parts[0], options);

        var data = Encoding.UTF8.GetBytes($"{parts[0]}.{parts[1]}");

        if (!JwsVerifier.Verify(options.SigningAlgorithm, verificationKey, data, Base64Url.DecodeFromChars(parts[2])))
            throw new BundleSignatureValidationException("JWT signature is not valid");

        var payload = JsonSerializer.Deserialize<BundleSignaturePayload>(Base64Url.DecodeFromChars(parts[1]));

        // Token without a scope is the same as the one with an empty scope.
        if (!string.Equals(payload?.Scope ?? string.Empty, options.Scope ?? string.Empty, StringComparison.Ordinal))
            throw new BundleSignatureValidationException("JWT scope mismatch");

        return payload?.Files?.ToHashSet() ?? [];
    }

    private static void ValidateHeader(string encodedHeader, SignatureValidationOptions options)
    {
        using var header = JsonDocument.Parse(Base64Url.DecodeFromChars(encodedHeader));

        if (!header.RootElement.TryGetProperty("alg", out var alg)
            || !string.Equals(alg.GetString(), options.SigningAlgorithm, StringComparison.Ordinal))
        {
            throw new BundleSignatureValidationException(
                $"JWT signing algorithm mismatch, expected {options.SigningAlgorithm}"
                );
        }

        if (!header.RootElement.TryGetProperty("kid", out var kidProperty))
            return;

        var kid = kidProperty.GetString();

        if (!string.IsNullOrWhiteSpace(kid) && !string.Equals(kid, options.VerificationKeyId, StringComparison.Ordinal))
            throw new BundleSignatureValidationException("KeyId mismatch");
    }
}