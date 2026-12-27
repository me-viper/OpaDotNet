using System.Globalization;
using System.Text;

namespace OpaDotNet.Wasm.GoCompat;

/// <summary>
/// Writes JSON in the form OPA hashes structured bundle files: no whitespace, sorted object keys, original number literals
/// and strings escaped like Go <c>encoding/json</c> does with HTML escaping disabled.
/// </summary>
internal static class GoCanonicalJson
{
    public static byte[] GetBytes(JsonElement element)
    {
        var result = new StringBuilder();
        Write(result, element);

        return Encoding.UTF8.GetBytes(result.ToString());
    }

    private static void Write(StringBuilder sb, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                WriteObject(sb, element);
                break;

            case JsonValueKind.Array:
                sb.Append('[');

                var first = true;

                foreach (var item in element.EnumerateArray())
                {
                    if (!first)
                        sb.Append(',');

                    first = false;
                    Write(sb, item);
                }

                sb.Append(']');
                break;

            case JsonValueKind.String:
                WriteString(sb, element.GetString()!);
                break;

            default:
                sb.Append(element.GetRawText());
                break;
        }
    }

    private static void WriteObject(StringBuilder sb, JsonElement element)
    {
        // Go compares strings as UTF-8 bytes, which is not the same as comparing UTF-16 code units.
        var properties = element.EnumerateObject()
            .Select(p => (Key: Encoding.UTF8.GetBytes(p.Name), p.Name, p.Value))
            .ToList();

        properties.Sort((x, y) => x.Key.AsSpan().SequenceCompareTo(y.Key));

        sb.Append('{');

        for (var i = 0; i < properties.Count; i++)
        {
            if (i > 0)
                sb.Append(',');

            WriteString(sb, properties[i].Name);
            sb.Append(':');
            Write(sb, properties[i].Value);
        }

        sb.Append('}');
    }

    private static void WriteString(StringBuilder sb, string value)
    {
        sb.Append('"');

        foreach (var c in value)
        {
            switch (c)
            {
                case '"':
                    sb.Append("\\\"");
                    break;

                case '\\':
                    sb.Append(@"\\");
                    break;

                case '\b':
                    sb.Append("\\b");
                    break;

                case '\f':
                    sb.Append("\\f");
                    break;

                case '\n':
                    sb.Append("\\n");
                    break;

                case '\r':
                    sb.Append("\\r");
                    break;

                case '\t':
                    sb.Append("\\t");
                    break;

                case < ' ' or '\u2028' or '\u2029':
                    sb.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:x4}");
                    break;

                default:
                    sb.Append(c);
                    break;
            }
        }

        sb.Append('"');
    }
}