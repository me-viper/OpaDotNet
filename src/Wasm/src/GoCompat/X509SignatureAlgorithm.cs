using System.Formats.Asn1;

namespace OpaDotNet.Wasm.GoCompat;

/// <summary>
/// https://pkg.go.dev/crypto/x509#SignatureAlgorithm.
/// </summary>
internal static class X509SignatureAlgorithm
{
    private const int Unknown = 0;

    /// <param name="identifier">DER encoded AlgorithmIdentifier.</param>
    /// <exception cref="AsnContentException">Identifier is malformed.</exception>
    public static int Read(ReadOnlyMemory<byte> identifier)
    {
        var (algorithm, parameters) = ReadIdentifier(new AsnReader(identifier, AsnEncodingRules.DER));

        return algorithm switch
        {
            "1.2.840.113549.1.1.4" => 2, // MD5WithRSA
            "1.2.840.113549.1.1.5" or "1.3.14.3.2.29" => 3, // SHA1WithRSA
            "1.2.840.113549.1.1.11" => 4, // SHA256WithRSA
            "1.2.840.113549.1.1.12" => 5, // SHA384WithRSA
            "1.2.840.113549.1.1.13" => 6, // SHA512WithRSA
            "1.2.840.10040.4.3" => 7, // DSAWithSHA1
            "2.16.840.1.101.3.4.3.2" => 8, // DSAWithSHA256
            "1.2.840.10045.4.1" => 9, // ECDSAWithSHA1
            "1.2.840.10045.4.3.2" => 10, // ECDSAWithSHA256
            "1.2.840.10045.4.3.3" => 11, // ECDSAWithSHA384
            "1.2.840.10045.4.3.4" => 12, // ECDSAWithSHA512
            "1.2.840.113549.1.1.10" => ReadRsaPss(parameters),
            "1.3.101.112" when parameters.IsEmpty => 16, // PureEd25519
            "2.16.840.1.101.3.4.3.17" when parameters.IsEmpty => 17, // MLDSA44
            "2.16.840.1.101.3.4.3.18" when parameters.IsEmpty => 18, // MLDSA65
            "2.16.840.1.101.3.4.3.19" when parameters.IsEmpty => 19, // MLDSA87
            _ => Unknown,
        };
    }

    // Go recognizes only the parameters which are used in practice: the same hash algorithm for the message and the mask
    // and salt of the same size as the hash.
    private static int ReadRsaPss(ReadOnlyMemory<byte> parameters)
    {
        const string mgf1 = "1.2.840.113549.1.1.8";

        try
        {
            var reader = new AsnReader(parameters, AsnEncodingRules.DER).ReadSequence();

            var (hash, hashParameters) = ReadIdentifier(reader.ReadSequence(ExplicitTag(0)));
            var (mask, maskParameters) = ReadIdentifier(reader.ReadSequence(ExplicitTag(1)));
            var (maskHash, maskHashParameters) = ReadIdentifier(new AsnReader(maskParameters, AsnEncodingRules.DER));
            var saltLength = reader.ReadSequence(ExplicitTag(2)).ReadInteger();
            var trailer = reader.HasData ? reader.ReadSequence(ExplicitTag(3)).ReadInteger() : 1;

            if (mask != mgf1 || maskHash != hash || trailer != 1 || !IsNull(hashParameters) || !IsNull(maskHashParameters))
                return Unknown;

            return hash switch
            {
                "2.16.840.1.101.3.4.2.1" when saltLength == 32 => 13, // SHA256WithRSAPSS
                "2.16.840.1.101.3.4.2.2" when saltLength == 48 => 14, // SHA384WithRSAPSS
                "2.16.840.1.101.3.4.2.3" when saltLength == 64 => 15, // SHA512WithRSAPSS
                _ => Unknown,
            };
        }
        catch (AsnContentException)
        {
            return Unknown;
        }
    }

    private static (string Algorithm, ReadOnlyMemory<byte> Parameters) ReadIdentifier(AsnReader reader)
    {
        var identifier = reader.ReadSequence();
        var algorithm = identifier.ReadObjectIdentifier();
        return (algorithm, identifier.HasData ? identifier.ReadEncodedValue() : ReadOnlyMemory<byte>.Empty);
    }

    private static Asn1Tag ExplicitTag(int value) => new(TagClass.ContextSpecific, value, true);

    private static bool IsNull(ReadOnlyMemory<byte> parameters)
        => parameters.IsEmpty || parameters.Span.SequenceEqual((ReadOnlySpan<byte>)[5, 0]);
}