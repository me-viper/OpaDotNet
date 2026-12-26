namespace OpaDotNet.Wasm.GoCompat;

[PublicAPI]
internal sealed record X509PolicyMappingJson
{
    public required string IssuerDomainPolicy { get; init; }

    public required string SubjectDomainPolicy { get; init; }
}