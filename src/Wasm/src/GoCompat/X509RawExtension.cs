using System.Formats.Asn1;

namespace OpaDotNet.Wasm.GoCompat;

internal sealed record X509RawExtension(string Oid, bool Critical, ReadOnlyMemory<byte> Value)
{
    /// <exception cref="AsnContentException">Extension is malformed.</exception>
    public static X509RawExtension Read(AsnReader reader)
    {
        var extension = reader.ReadSequence();
        var oid = extension.ReadObjectIdentifier();
        var critical = extension.HasData && extension.PeekTag() == Asn1Tag.Boolean && extension.ReadBoolean();

        return new(oid, critical, extension.ReadOctetString());
    }

    public X509ExtJson ToJson() => new()
    {
        Critical = Critical,
        Id = GoCompatExtensions.ParseOid(Oid),
        Value = Convert.ToBase64String(Value.Span),
    };
}