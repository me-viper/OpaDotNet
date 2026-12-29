using System.Globalization;
using System.Text;

namespace OpaDotNet.Wasm.Rego;

/// <summary>
/// Formats values the way OPA does when it converts them to text. Unlike JSON, sets are supported, sets and objects are
/// sorted and there are spaces between elements.
/// </summary>
internal static class RegoValueFormatter
{
    public static string Format(RegoValue value)
    {
        var result = new StringBuilder();
        Append(result, value);
        return result.ToString();
    }

    private static void Append(StringBuilder result, RegoValue value)
    {
        switch (value.Kind)
        {
            case RegoValueKind.String:
                AppendQuoted(result, value.Text);
                break;

            case RegoValueKind.Set when value.Members.IsEmpty:
                result.Append("set()");
                break;

            case RegoValueKind.Set:
                AppendAll(result, '{', value.Members.Order(ValueComparer.Instance), '}');
                break;

            case RegoValueKind.Array:
                AppendAll(result, '[', value.Items, ']');
                break;

            case RegoValueKind.Object:
                result.Append('{');
                var separator = string.Empty;

                foreach (var (key, item) in SortProperties(value))
                {
                    result.Append(separator);
                    Append(result, key);
                    result.Append(": ");
                    Append(result, item);
                    separator = ", ";
                }

                result.Append('}');
                break;

            default:
                result.Append(value.Text);
                break;
        }
    }

    private static void AppendAll(StringBuilder result, char start, IEnumerable<RegoValue> items, char end)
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

    private static IEnumerable<KeyValuePair<RegoValue, RegoValue>> SortProperties(RegoValue obj)
        => obj.Properties.OrderBy(p => p.Key, ValueComparer.Instance);

    /// <summary>
    /// Port of https://pkg.go.dev/github.com/open-policy-agent/opa/v1/ast#Compare.
    /// </summary>
    private sealed class ValueComparer : IComparer<RegoValue>
    {
        public static readonly ValueComparer Instance = new();

        public int Compare(RegoValue? x, RegoValue? y)
        {
            ArgumentNullException.ThrowIfNull(x);
            ArgumentNullException.ThrowIfNull(y);

            // Kinds are declared in the same order as in OPA.
            if (x.Kind != y.Kind)
                return x.Kind.CompareTo(y.Kind);

            return x.Kind switch
            {
                RegoValueKind.Null => 0,
                RegoValueKind.Boolean => bool.Parse(x.Text).CompareTo(bool.Parse(y.Text)),
                RegoValueKind.Number => RegoValue.CompareNumbers(x, y),
                RegoValueKind.String => CompareStrings(x.Text, y.Text),
                RegoValueKind.Array => CompareAll(x.Items, y.Items),
                RegoValueKind.Object => CompareAll(Flatten(x), Flatten(y)),
                _ => CompareAll(x.Members.Order(this).ToArray(), y.Members.Order(this).ToArray()),
            };
        }

        // Go compares strings as UTF-8. The result is different from ordinal comparison for surrogate pairs.
        private static int CompareStrings(string x, string y)
            => Encoding.UTF8.GetBytes(x).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(y));

        // Objects are compared as a sequence of sorted keys, each followed by its value.
        private static RegoValue[] Flatten(RegoValue obj)
            => SortProperties(obj).SelectMany(p => new[] { p.Key, p.Value }).ToArray();

        private int CompareAll(IReadOnlyList<RegoValue> x, IReadOnlyList<RegoValue> y)
        {
            for (var i = 0; i < Math.Min(x.Count, y.Count); i++)
            {
                if (Compare(x[i], y[i]) is var result && result != 0)
                    return result;
            }

            return x.Count.CompareTo(y.Count);
        }
    }
}