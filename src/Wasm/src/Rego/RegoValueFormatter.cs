using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace OpaDotNet.Wasm.Rego;

/// <summary>
/// Formats values the way OPA does when it converts them to text. Unlike JSON, sets are supported, sets and objects are
/// sorted and there are spaces between elements.
/// </summary>
internal static class RegoValueFormatter
{
    public static string Format(JsonNode? value)
    {
        var result = new StringBuilder();
        Append(result, value);
        return result.ToString();
    }

    private static void Append(StringBuilder result, JsonNode? value)
    {
        switch (value)
        {
            case null:
                result.Append("null");
                break;

            case JsonArray array when array.TryGetRegoSetArray(out var set):
                if (set.Count == 0)
                    result.Append("set()");
                else
                    AppendAll(result, '{', set.Order(ValueComparer.Instance), '}');

                break;

            case JsonArray array:
                AppendAll(result, '[', array, ']');
                break;

            case JsonObject obj:
                result.Append('{');
                var separator = string.Empty;

                foreach (var (key, item) in SortProperties(obj))
                {
                    result.Append(separator);
                    AppendQuoted(result, key);
                    result.Append(": ");
                    Append(result, item);
                    separator = ", ";
                }

                result.Append('}');
                break;

            default:
                if (value.GetValueKind() == JsonValueKind.String)
                    AppendQuoted(result, value.GetValue<string>());
                else
                    result.Append(value.ToJsonString());

                break;
        }
    }

    private static void AppendAll(StringBuilder result, char start, IEnumerable<JsonNode?> items, char end)
    {
        result.Append(start);
        var separator = string.Empty;

        foreach (var item in items)
        {
            result.Append(separator);
            Append(result, item);
            separator = ", ";
        }

        result.Append(end);
    }

    /// <summary>
    /// Port of https://pkg.go.dev/strconv#Quote.
    /// </summary>
    private static void AppendQuoted(StringBuilder result, string value)
    {
        result.Append('"');

        foreach (var rune in value.EnumerateRunes())
        {
            var escaped = rune.Value switch
            {
                '"' => "\\\"",
                '\\' => @"\\",
                '\a' => @"\a",
                '\b' => @"\b",
                '\f' => @"\f",
                '\n' => @"\n",
                '\r' => @"\r",
                '\t' => @"\t",
                '\v' => @"\v",
                < ' ' or 0x7f => string.Create(CultureInfo.InvariantCulture, $@"\x{rune.Value:x2}"),
                _ when IsPrintable(rune) => null,
                <= 0xffff => string.Create(CultureInfo.InvariantCulture, $@"\u{rune.Value:x4}"),
                _ => string.Create(CultureInfo.InvariantCulture, $@"\U{rune.Value:x8}"),
            };

            if (escaped != null)
                result.Append(escaped);
            else
                result.Append(rune.ToString());
        }

        result.Append('"');
    }

    private static bool IsPrintable(Rune rune) => rune.Value == ' ' || Rune.GetUnicodeCategory(rune) is not (
        UnicodeCategory.Control
        or UnicodeCategory.Format
        or UnicodeCategory.Surrogate
        or UnicodeCategory.PrivateUse
        or UnicodeCategory.OtherNotAssigned
        or UnicodeCategory.SpaceSeparator
        or UnicodeCategory.LineSeparator
        or UnicodeCategory.ParagraphSeparator);

    private static IEnumerable<KeyValuePair<string, JsonNode?>> SortProperties(JsonObject obj)
        => obj.OrderBy(p => p.Key, Comparer<string>.Create(CompareStrings));

    // Go compares strings as UTF-8. The result is different from ordinal comparison for surrogate pairs.
    private static int CompareStrings(string x, string y)
        => Encoding.UTF8.GetBytes(x).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(y));

    /// <summary>
    /// Port of https://pkg.go.dev/github.com/open-policy-agent/opa/v1/ast#Compare for JSON values.
    /// </summary>
    private sealed class ValueComparer : IComparer<JsonNode?>
    {
        public static readonly ValueComparer Instance = new();

        public int Compare(JsonNode? x, JsonNode? y)
        {
            var order = GetTypeOrder(x);
            var result = order.CompareTo(GetTypeOrder(y));

            if (result != 0 || x == null || y == null)
                return result;

            return order switch
            {
                1 => x.GetValue<bool>().CompareTo(y.GetValue<bool>()),
                2 => CompareNumbers(x.ToJsonString(), y.ToJsonString()),
                3 => CompareStrings(x.GetValue<string>(), y.GetValue<string>()),
                4 => CompareAll(x.AsArray(), y.AsArray()),
                5 => CompareObjects(x.AsObject(), y.AsObject()),
                _ => CompareAll(GetSortedSet(x), GetSortedSet(y)),
            };
        }

        private static int GetTypeOrder(JsonNode? value) => value?.GetValueKind() switch
        {
            null or JsonValueKind.Null => 0,
            JsonValueKind.True or JsonValueKind.False => 1,
            JsonValueKind.Number => 2,
            JsonValueKind.String => 3,
            JsonValueKind.Array => value.IsRegoSet() ? 6 : 4,
            _ => 5,
        };

        private static JsonNode?[] GetSortedSet(JsonNode value)
            => value.AsArray().TryGetRegoSetArray(out var set) ? set.Order(Instance).ToArray() : [];

        private static int CompareNumbers(string x, string y)
        {
            var culture = CultureInfo.InvariantCulture;

            if (decimal.TryParse(x, NumberStyles.Float, culture, out var dx)
                && decimal.TryParse(y, NumberStyles.Float, culture, out var dy))
            {
                return dx.CompareTo(dy);
            }

            return double.Parse(x, NumberStyles.Float, culture).CompareTo(double.Parse(y, NumberStyles.Float, culture));
        }

        private int CompareAll(IList<JsonNode?> x, IList<JsonNode?> y)
        {
            for (var i = 0; i < Math.Min(x.Count, y.Count); i++)
            {
                if (Compare(x[i], y[i]) is var result && result != 0)
                    return result;
            }

            return x.Count.CompareTo(y.Count);
        }

        private int CompareObjects(JsonObject x, JsonObject y)
        {
            foreach (var (px, py) in SortProperties(x).Zip(SortProperties(y)))
            {
                var result = CompareStrings(px.Key, py.Key);

                if (result == 0)
                    result = Compare(px.Value, py.Value);

                if (result != 0)
                    return result;
            }

            return x.Count.CompareTo(y.Count);
        }
    }
}