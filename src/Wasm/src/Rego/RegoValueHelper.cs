using System.Text.Json.Nodes;

using OpaDotNet.Wasm.Internal;

namespace OpaDotNet.Wasm.Rego;

internal static class RegoValueHelper
{
    public static bool TryGetRegoSetArray(
        this JsonArray ar,
        [MaybeNullWhen(false)] out JsonArray set)
    {
        ArgumentNullException.ThrowIfNull(ar);

        set = null;

        if (!ar.IsRegoSet())
            return false;

        try
        {
            set = ar[0]!["__rego_set"]!.AsArray();
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        return true;
    }

    public static bool IsRegoSet(this JsonNode? node) => node is JsonArray ar && ar.IsRegoSet();

    public static bool IsRegoSet(this JsonArray? ar)
    {
        if (ar == null)
            return false;

        if (ar.Count != 1)
            return false;

        return ar[0] is JsonObject { Count: 1 } jo && jo["__rego_set"] is JsonArray;
    }

    public static string JsonFromRegoValue(string s) => ConvertOpaJson(
        s,
        """[{"__rego_set":[]}]""",
        """[{"__rego_set":[""",
        "]}]"
        );

    /// <summary>
    /// Converts object key which is not a string the way OPA does for JSON: key is JSON text and sets are arrays.
    /// Result is escaped, so it can be used as a content of JSON string.
    /// </summary>
    internal static string JsonKeyFromRegoValue(ReadOnlySpan<char> s) => ConvertOpaJson(s, "[]", "[", "]")
        .Replace(@"\", @"\\", StringComparison.Ordinal)
        .Replace("\"", "\\\"", StringComparison.Ordinal);

    private static string ConvertOpaJson(
        ReadOnlySpan<char> s,
        ReadOnlySpan<char> emptySet,
        ReadOnlySpan<char> startSet,
        ReadOnlySpan<char> endSet)
    {
        var reader = new OpaJsonReader(s);

#pragma warning disable CA2000
        var sb = new ValueStringBuilder(s.Length);
#pragma warning restore CA2000

        try
        {
            Span<bool> writeSeparator = stackalloc bool[OpaJsonReader.MaxDepth + 1];
            var depth = 0;

            while (reader.Read())
            {
                switch (reader.Token.TokenType)
                {
                    case OpaJsonTokenType.ObjectStart:
                    case OpaJsonTokenType.ArrayStart:
                    case OpaJsonTokenType.SetStart:
                        if (writeSeparator[depth])
                            sb.Append(',');
                        else
                            writeSeparator[depth] = true;

                        depth++;

                        if (depth > OpaJsonReader.MaxDepth)
                            throw new InvalidOperationException($"Maximum depth {OpaJsonReader.MaxDepth} reached");

                        break;

                    case OpaJsonTokenType.PropertyName:
                    case OpaJsonTokenType.Null:
                    case OpaJsonTokenType.EmptySet:
                    case OpaJsonTokenType.String:
                    case OpaJsonTokenType.Value:
                        if (writeSeparator[depth])
                            sb.Append(',');
                        else
                            writeSeparator[depth] = true;

                        break;

                    case OpaJsonTokenType.ObjectEnd:
                    case OpaJsonTokenType.ArrayEnd:
                    case OpaJsonTokenType.SetEnd:
                        writeSeparator[depth] = false;
                        depth--;
                        break;
                }

                switch (reader.Token.TokenType)
                {
                    case OpaJsonTokenType.ObjectStart:
                        sb.Append('{');
                        break;
                    case OpaJsonTokenType.PropertyName:
                        writeSeparator[depth] = false;
                        sb.AppendQuoted(reader.Token.Buf);
                        sb.Append(':');
                        break;
                    case OpaJsonTokenType.ObjectEnd:
                        sb.Append('}');
                        break;
                    case OpaJsonTokenType.ArrayStart:
                        sb.Append('[');
                        break;
                    case OpaJsonTokenType.ArrayEnd:
                        sb.Append(']');
                        break;
                    case OpaJsonTokenType.SetStart:
                        sb.Append(startSet);
                        break;
                    case OpaJsonTokenType.SetEnd:
                        sb.Append(endSet);
                        break;
                    case OpaJsonTokenType.Null:
                        sb.Append("null");
                        break;
                    case OpaJsonTokenType.EmptySet:
                        sb.Append(emptySet);
                        break;
                    case OpaJsonTokenType.String:
                        sb.AppendQuoted(reader.Token.Buf);
                        break;
                    case OpaJsonTokenType.Value:
                        var value = reader.Token.Buf;

                        // Rego number literals can omit the leading zero (.5, -.5), JSON can't.
                        if (value is ['-', '.', ..])
                        {
                            sb.Append('-');
                            value = value[1..];
                        }

                        if (value is ['.', ..])
                            sb.Append('0');

                        sb.Append(value);
                        break;
                    default:
                        throw new InvalidOperationException($"Unexpected token: {reader.Token.TokenType}");
                }
            }

            return sb.ToString();
        }
        catch
        {
            sb.Dispose();
            throw;
        }
    }
}