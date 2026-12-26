namespace OpaDotNet.Wasm.GoCompat;

[PublicAPI]
internal record X509NamesJson
{
    public int[]? Type { get; set; }

    public string? Value { get; set; }
}