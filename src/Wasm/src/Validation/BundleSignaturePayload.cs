using System.Text.Json.Serialization;

namespace OpaDotNet.Wasm.Validation;

[UsedImplicitly]
internal record BundleSignaturePayload
{
    [JsonPropertyName("files")]
    public List<SignedFile>? Files { get; init; }

    [JsonPropertyName("scope")]
    public string? Scope { get; init; }
}