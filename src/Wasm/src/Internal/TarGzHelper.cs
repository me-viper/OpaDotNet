using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

using OpaDotNet.Wasm.GoCompat;
using OpaDotNet.Wasm.Validation;

namespace OpaDotNet.Wasm.Internal;

internal static class TarGzHelper
{
    private const string PolicyFile = "policy.wasm";

    private const string JsonDataFile = "data.json";

    private const string ManifestFile = ".manifest";

    private const string SignaturesFile = ".signatures.json";

    private static readonly JsonDocumentOptions StructuredFileOptions = new()
    {
        MaxDepth = 1024,

        // Which of the duplicates is used depends on the parser, so what was signed might be not what is evaluated.
        AllowDuplicateProperties = false,
    };

    // Name is the only thing that both validation and loading should use to tell what the entry is.
    private readonly record struct BundleEntry(string Name, byte[] Content);

    public static OpaPolicy ReadBundleAndValidate(Stream archive, SignatureValidationOptions options)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(options);

        var entries = ReadEntries(archive);

        if (options.Validation != SignatureValidationType.Skip)
            ValidateBundle(entries, options);

        byte[]? policy = null;
        byte[]? data = null;

        foreach (var entry in entries)
        {
            if (string.Equals(entry.Name, PolicyFile, StringComparison.OrdinalIgnoreCase))
                policy = entry.Content;
            else if (string.Equals(entry.Name, JsonDataFile, StringComparison.OrdinalIgnoreCase))
                data = entry.Content;
        }

        if (policy == null)
            throw new OpaRuntimeException("Bundle does not contain policy.wasm file");

        return new(policy, data ?? Memory<byte>.Empty);
    }

    private static List<BundleEntry> ReadEntries(Stream archive)
    {
        using var gzip = new GZipStream(archive, CompressionMode.Decompress);
        using var tr = new TarReader(gzip);

        var result = new List<BundleEntry>();

        while (tr.GetNextEntry() is { } entry)
        {
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile))
                continue;

            using var ms = new MemoryStream();

            // Empty files have no data stream.
            entry.DataStream?.CopyTo(ms);

            var name = entry.Name.StartsWith('/') ? entry.Name[1..] : entry.Name;
            result.Add(new(name, ms.ToArray()));
        }

        return result;
    }

    private static bool IsSignaturesFile(BundleEntry entry)
        => string.Equals(entry.Name, SignaturesFile, StringComparison.OrdinalIgnoreCase);

    private static void ValidateBundle(List<BundleEntry> entries, SignatureValidationOptions options)
    {
        var signatureEntries = entries.Where(IsSignaturesFile).ToList();

        if (signatureEntries.Count == 0)
        {
            if (options.Validation == SignatureValidationType.Required || options.HasVerificationKey)
                throw new BundleSignatureValidationException("Signature validation options configured but bundle is not signed");

            return;
        }

        if (signatureEntries.Count > 1)
            throw new BundleSignatureValidationException("Bundle contains multiple signatures files");

        var signedFiles = new Dictionary<string, SignedFile>(StringComparer.Ordinal);

        foreach (var file in options.Validator.Validate(ReadSignatures(signatureEntries[0].Content), options))
        {
            if (file?.Name == null)
                throw new BundleSignatureValidationException("Signature contains a file without a name");

            signedFiles[file.Name] = file;
        }

        var missingFiles = signedFiles.Keys.ToHashSet(StringComparer.Ordinal);

        foreach (var entry in entries)
        {
            if (IsSignaturesFile(entry))
                continue;

            missingFiles.Remove(entry.Name);

            if (IsExcluded(entry.Name, options))
                continue;

            if (!signedFiles.TryGetValue(entry.Name, out var signedFile))
            {
                throw new BundleSignatureValidationException(
                    $"File {entry.Name} is present in the bundle but missing in signature"
                    );
            }

            ValidateEntry(signedFile, entry);
        }

        missingFiles.RemoveWhere(p => IsExcluded(p, options));

        if (missingFiles.Count > 0)
        {
            var files = string.Join(';', missingFiles);

            throw new BundleSignatureValidationException(
                $"Files '{files}' are present in the signature but missing in the bundle"
                );
        }
    }

    private static bool IsExcluded(string name, SignatureValidationOptions options)
        => options.ExcludeFiles.Contains(name) || options.ExcludeFiles.Any(p => GoGlob.IsMatch(p, name));

    private static BundleSignatures ReadSignatures(byte[] content)
    {
        try
        {
            return JsonSerializer.Deserialize<BundleSignatures>(content)
                ?? throw new BundleSignatureValidationException("Failed to deserialize signatures file");
        }
        catch (JsonException ex)
        {
            throw new BundleSignatureValidationException("Failed to deserialize signatures file", ex);
        }
    }

    /// <summary>
    /// Structured files are hashed in the canonical form, so the hash doesn't depend on the formatting.
    /// </summary>
    private static byte[] GetHashedContent(BundleEntry entry)
    {
        var fileName = entry.Name[(entry.Name.LastIndexOf('/') + 1)..];
        var isYaml = fileName is "data.yaml" or "data.yml";

        if (!isYaml && fileName is not (JsonDataFile or ManifestFile))
            return entry.Content;

        try
        {
            using var json = ParseStructuredFile(entry.Content, isYaml);
            return GoCanonicalJson.GetBytes(json.RootElement);
        }
        catch (Exception ex)
        {
            throw new BundleSignatureValidationException($"Failed to parse {entry.Name}", ex);
        }
    }

    private static JsonDocument ParseStructuredFile(byte[] content, bool isYaml)
    {
        ReadOnlyMemory<byte> bytes = content;

        if (bytes.Span.StartsWith(Encoding.UTF8.Preamble))
            bytes = bytes[Encoding.UTF8.Preamble.Length..];

        try
        {
            return JsonDocument.Parse(bytes, StructuredFileOptions);
        }
        catch (JsonException) when (isYaml)
        {
            var yaml = DefaultOpaImportsAbi.YamlUnmarshal(Encoding.UTF8.GetString(bytes.Span));
            return JsonSerializer.SerializeToDocument(yaml);
        }
    }

    private static void ValidateEntry(SignedFile signedFile, BundleEntry entry)
    {
        // We don't support: SHA-224, SHA-512-224, SHA-512-256.
        Func<byte[], byte[]> calcHash = signedFile.Algorithm switch
        {
            "MD5" => MD5.HashData,
            "SHA-1" => SHA1.HashData,
            "SHA-256" => SHA256.HashData,
            "SHA-384" => SHA384.HashData,
            "SHA-512" => SHA512.HashData,
            _ => throw new BundleSignatureValidationException(
                $"Unsupported hashing algorithm {signedFile.Algorithm} for {signedFile.Name}"
                ),
        };

        var hash = Convert.ToHexString(calcHash(GetHashedContent(entry)));

        if (string.Equals(signedFile.Hash, hash, StringComparison.OrdinalIgnoreCase))
            return;

        throw new BundleChecksumValidationException(entry.Name, signedFile.Algorithm, signedFile.Hash, hash);
    }
}