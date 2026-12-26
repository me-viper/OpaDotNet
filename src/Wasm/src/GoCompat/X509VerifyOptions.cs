using System.Globalization;
using System.Text.Json.Nodes;

namespace OpaDotNet.Wasm.GoCompat;

/// <summary>
/// Subset of https://pkg.go.dev/crypto/x509#VerifyOptions which can be set from a policy.
/// </summary>
internal sealed record X509VerifyOptions
{
    public const string AnyKeyUsage = "2.5.29.37.0";

    private const string ServerAuth = "1.3.6.1.5.5.7.3.1";

    private static readonly Dictionary<string, string> KnownKeyUsages = new(StringComparer.Ordinal)
    {
        ["KeyUsageAny"] = AnyKeyUsage,
        ["KeyUsageServerAuth"] = ServerAuth,
        ["KeyUsageClientAuth"] = "1.3.6.1.5.5.7.3.2",
        ["KeyUsageCodeSigning"] = "1.3.6.1.5.5.7.3.3",
        ["KeyUsageEmailProtection"] = "1.3.6.1.5.5.7.3.4",
        ["KeyUsageIPSECEndSystem"] = "1.3.6.1.5.5.7.3.5",
        ["KeyUsageIPSECTunnel"] = "1.3.6.1.5.5.7.3.6",
        ["KeyUsageIPSECUser"] = "1.3.6.1.5.5.7.3.7",
        ["KeyUsageTimeStamping"] = "1.3.6.1.5.5.7.3.8",
        ["KeyUsageOCSPSigning"] = "1.3.6.1.5.5.7.3.9",
        ["KeyUsageMicrosoftServerGatedCrypto"] = "1.3.6.1.4.1.311.10.3.3",
        ["KeyUsageNetscapeServerGatedCrypto"] = "2.16.840.1.113730.4.1",
        ["KeyUsageMicrosoftCommercialCodeSigning"] = "1.3.6.1.4.1.311.2.1.22",
        ["KeyUsageMicrosoftKernelCodeSigning"] = "1.3.6.1.4.1.311.61.1.1",
    };

    public static X509VerifyOptions Default { get; } = new();

    /// <summary>
    /// Host name or IP address leaf certificate should be valid for. Not checked if empty.
    /// </summary>
    public string? DnsName { get; private init; }

    /// <summary>
    /// UTC time to verify certificates at. Current time is used if <c>null</c>.
    /// </summary>
    public DateTime? CurrentTime { get; private init; }

    /// <summary>
    /// OIDs of acceptable extended key usages.
    /// </summary>
    public IReadOnlyCollection<string> KeyUsages { get; private init; } = [ServerAuth];

    public static X509VerifyOptions Parse(JsonObject options)
    {
        var result = Default;

        foreach (var (key, value) in options)
        {
            switch (key)
            {
                case "DNSName":
                    if (value?.GetValueKind() != JsonValueKind.String)
                        throw Error("'DNSName' should be a string");

                    result = result with { DnsName = value.GetValue<string>().Trim('"') };
                    break;

                case "CurrentTime":
                    var ns = ParseInteger(key, value);
                    result = result with { CurrentTime = DateTime.UnixEpoch.AddTicks(ns / TimeSpan.NanosecondsPerTick) };
                    break;

                case "MaxConstraintComparisons":
                    // Go validates the value but doesn't use it.
                    ParseInteger(key, value);
                    break;

                case "KeyUsages":
                    var usages = ParseKeyUsages(value);

                    if (usages.Count > 0)
                        result = result with { KeyUsages = usages };

                    break;

                default:
                    throw Error("invalid key option");
            }
        }

        return result;
    }

    private static long ParseInteger(string key, JsonNode? value)
    {
        if (value?.GetValueKind() != JsonValueKind.Number)
            throw Error($"'{key}' should be a number");

        if (!long.TryParse(value.ToJsonString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var result))
            throw Error($"'{key}' should be a valid int64 number");

        return result;
    }

    private static List<string> ParseKeyUsages(JsonNode? value)
    {
        if (value is not JsonArray usages)
            throw Error("'KeyUsages' should be an Array or Set");

        var result = new List<string>();
        var invalid = new List<string>();

        foreach (var usage in usages)
        {
            // OPA ignores entries which are not strings.
            if (usage?.GetValueKind() != JsonValueKind.String)
                continue;

            var name = usage.GetValue<string>().Trim('"');

            if (KnownKeyUsages.TryGetValue(name, out var oid))
                result.Add(oid);
            else
                invalid.Add(name);
        }

        if (invalid.Count > 0)
            throw Error($"invalid entries for 'KeyUsages' found: [{string.Join(' ', invalid)}]");

        return result;
    }

    private static OpaBuiltinException Error(string message) => new(message);
}