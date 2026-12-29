using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;

using OpaDotNet.Wasm.Internal;
using OpaDotNet.Wasm.Rego;

namespace OpaDotNet.Wasm;

public partial class DefaultOpaImportsAbi
{
    private static int[] IndexOfN(string haystack, string needle)
    {
        if (haystack.Any(char.IsSurrogate))
            return IndexOfNSurogate(haystack, needle);

        var result = new List<int>();

        var index = haystack.IndexOf(needle, StringComparison.Ordinal);

        while (index > -1)
        {
            result.Add(index);
            index = haystack.IndexOf(needle, index + 1, StringComparison.Ordinal);
        }

        return result.ToArray();
    }

    private static int[] IndexOfNSurogate(string haystack, string needle)
    {
        var result = new List<int>();

        var n = UChars(needle).ToArray();
        var h = UChars(haystack).ToArray();

        for (var i = 0; i <= h.Length - n.Length; i++)
        {
            int k;

            for (k = 0; k < n.Length; k++)
            {
                if (!string.Equals(n[k], h[i + k], StringComparison.OrdinalIgnoreCase))
                    break;
            }

            if (k == n.Length)
                result.Add(i);
        }

        return result.ToArray();

        static IEnumerable<string> UChars(string s)
        {
            var e = StringInfo.GetTextElementEnumerator(s);

            while (e.MoveNext())
                yield return e.GetTextElement();
        }
    }

    private static string FormatString(RegoValue? value)
    {
        return value switch
        {
            null => "null",
            { Kind: RegoValueKind.String or RegoValueKind.Number or RegoValueKind.Boolean } => value.Text,
            _ => RegoValueFormatter.Format(value),
        };
    }

    // Integers have no size limit in OPA.
    private static BigInteger ReadInteger(RegoValue value)
        => BigInteger.Parse(ReadNumber(value), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    private static double? ReadFloat(RegoValue? value)
    {
        if (value == null)
            return null;

        var result = double.Parse(ReadNumber(value), NumberStyles.Float, CultureInfo.InvariantCulture);

        return double.IsFinite(result) ? result : throw new FormatException("Number is out of range");
    }

    private static string ReadNumber(RegoValue value)
        => IsNumber(value) ? value.Text : throw new FormatException($"Expected number but got {value.Kind}");

    private static bool? ReadBoolean(RegoValue? value) => value switch
    {
        null => null,
        { Kind: RegoValueKind.Boolean } => bool.Parse(value.Text),
        _ => throw new FormatException($"Expected boolean but got {value.Kind}"),
    };

    // Negative numbers are formatted as a sign followed by the absolute value and not as two's complement.
    private static string FormatInteger(BigInteger value, int numberBase)
    {
        if (value.IsZero)
            return "0";

        var digits = new StringBuilder();

        for (var rest = BigInteger.Abs(value); !rest.IsZero; rest /= numberBase)
            digits.Insert(0, "0123456789abcdef"[(int)(rest % numberBase)]);

        if (value.Sign < 0)
            digits.Insert(0, '-');

        return digits.ToString();
    }

    private static (object?, char) FormatHex(RegoValue? node, char format)
    {
        if (node == null)
            return (null, format);

        var value = ReadInteger(node);

        // Unlike BigInteger, long is formatted without an extra leading zero.
        if (value.Sign >= 0 && value <= long.MaxValue)
            return ((long)value, format);

        var result = FormatInteger(value, 16);

        return (format == 'X' ? result.ToUpperInvariant() : result, 's');
    }

    private static IReadOnlyDictionary<char, Func<RegoValue?, (object?, char)>> _formats =
        new Dictionary<char, Func<RegoValue?, (object?, char)>>
        {
            { 's', p => (FormatString(p), 's') },
            { 'd', p => (p == null ? null : ReadInteger(p), 'd') },
            { 'b', p => (p == null ? string.Empty : FormatInteger(ReadInteger(p), 2), 's') },
            { 'o', p => (p == null ? string.Empty : FormatInteger(ReadInteger(p), 8), 's') },
            { 'x', p => FormatHex(p, 'x') },
            { 'X', p => FormatHex(p, 'X') },
            { 't', p => (ReadBoolean(p), 's') },
            { 'e', p => (ReadFloat(p), 'e') },
            { 'E', p => (ReadFloat(p), 'E') },
            { 'f', p => (ReadFloat(p), 'f') },
            { 'F', p => (ReadFloat(p), 'F') },
            { 'g', p => (ReadFloat(p), 'g') },
            { 'G', p => (ReadFloat(p), 'G') },
            { 'v', p => (FormatString(p), 's') },
        };

    private static bool IsNumber(RegoValue? value) => value?.Kind == RegoValueKind.Number;

    private static string FormatValue(
        RegoValue? node,
        char verb,
        Func<RegoValue?, (object?, char)> formatter,
        int precision)
    {
        // Everything except numbers is formatted as a string.
        if (verb is 'x' or 'X' && !IsNumber(node))
        {
            // Precision is the number of bytes.
            var bytes = Encoding.UTF8.GetBytes(FormatString(node)).AsSpan();

            if (precision >= 0 && precision < bytes.Length)
                bytes = bytes[..precision];

            return verb == 'x' ? Convert.ToHexStringLower(bytes) : Convert.ToHexString(bytes);
        }

        var (value, fmt) = formatter(node);

        if (verb is 's' or 'v')
        {
            var text = (string)value!;

            // Precision is the number of code points.
            return precision < 0 || IsNumber(node)
                ? text
                : string.Concat(text.EnumerateRunes().Take(precision).Select(p => p.ToString()));
        }

        // Precision is 6 by default.
        if (precision < 0 && fmt is ('f' or 'F' or 'e' or 'E' or 'g' or 'G'))
            precision = 6;

        var formatStr = precision < 0 ? $"{{0:{fmt}}}" : $"{{0:{fmt}{precision}}}";

        return string.Format(CultureInfo.InvariantCulture, formatStr, value);
    }

    private static void AppendPadded(StringBuilder result, string text, int width, bool padZeros, bool isNumber)
    {
        const int maxWidth = 1_000_000;

        if (width > maxWidth)
            throw new FormatException($"Width {width} is too large");

        // Width is the number of code points.
        var padding = width - text.EnumerateRunes().Count();

        if (padding > 0)
        {
            // Zeros go after the sign.
            if (padZeros && isNumber && text.StartsWith('-'))
            {
                result.Append('-');
                text = text[1..];
            }

            result.Append(padZeros ? '0' : ' ', padding);
        }

        result.Append(text);
    }

    private static string? Sprintf(string format, RegoValue values)
    {
        if (values.Kind != RegoValueKind.Array)
            return null;

        var items = values.Items;

        var result = new StringBuilder();
        var i = 0;
        var valueIndex = 0;

        Span<char> widthChars = stackalloc char[10];
        Span<char> precisionChars = stackalloc char[10];

        while (i < format.Length)
        {
            if (format[i] != '%')
            {
                result.Append(format[i]);
                i++;
                continue;
            }

            i++;

            if (i >= format.Length)
                break;

            if (format[i] == '%')
            {
                result.Append('%');
                i++;
                continue;
            }

            widthChars.Clear();
            var widthIndex = -1;
            var padZeros = format[i] == '0';

            while (char.IsDigit(format[i]))
            {
                widthChars[++widthIndex] = format[i];
                i++;
            }

            // Zero means there is no padding.
            var width = 0;

            if (widthIndex >= 0)
                width = int.Parse(widthChars[.. (widthIndex + 1)]);

            precisionChars.Clear();
            var precisionIndex = -1;

            if (format[i] == '.')
            {
                i++;

                while (char.IsDigit(format[i]))
                {
                    precisionChars[++precisionIndex] = format[i];
                    i++;
                }
            }

            var precision = -1;

            if (precisionIndex >= 0)
                precision = int.Parse(precisionChars[.. (precisionIndex + 1)]);

            if (!_formats.TryGetValue(format[i], out var val))
                throw new FormatException($"Unknown format {format[i]}");

            var value = items[valueIndex] is { Kind: not RegoValueKind.Null } item ? item : null;
            var text = FormatValue(value, format[i], val, precision);

            // Precision of integers is the minimum number of digits, zeros are not used for padding in this case.
            var isNumber = IsNumber(value);

            if (precision >= 0 && isNumber && format[i] is ('d' or 'b' or 'o' or 'x' or 'X'))
                padZeros = false;

            AppendPadded(result, text, width, padZeros, isNumber);

            valueIndex++;
            i++;
        }

        return result.ToString();
    }

    private static bool? AnyPrefixMatch(JsonNode? search, JsonNode? baseStr)
    {
        if (!search.TryGetArray<string>(out var sa))
            return null;

        if (!baseStr.TryGetArray<string>(out var ba))
            return null;

        return AnyPrefixMatch(sa, ba);
    }

    private static bool AnyPrefixMatch(IEnumerable<string> search, IEnumerable<string> baseStr)
    {
        return search.Any(p => baseStr.Any(p.StartsWith));
    }

    private static bool? AnySuffixMatch(JsonNode? search, JsonNode? baseStr)
    {
        if (!search.TryGetArray<string>(out var sa))
            return null;

        if (!baseStr.TryGetArray<string>(out var ba))
            return null;

        return AnySuffixMatch(sa, ba);
    }

    private static bool AnySuffixMatch(IEnumerable<string> search, IEnumerable<string> baseStr)
    {
        return search.Any(p => baseStr.Any(p.EndsWith));
    }

    private static readonly IReadOnlySet<char> GlobChars = new HashSet<char>(['*', '?', '\\', '[', ']', '{', '}']);

    private static string GlobQuoteMeta(string pattern)
    {
        var sb = new StringBuilder();

        foreach (var ch in pattern)
        {
            if (GlobChars.Contains(ch))
                sb.Append('\\');

            sb.Append(ch);
        }

        return sb.ToString();
    }

    private static int StringCount(string search, string substring)
    {
        var count = 0;
        var i = 0;

        // OPA behaves this way.
        if (substring.Length == 0)
            return search.Length + 1;

        while (i < search.Length)
        {
            var index = search[i..].IndexOf(substring, StringComparison.Ordinal);

            if (index == -1)
                break;

            count++;
            i += index + substring.Length;
        }

        return count;
    }

    private static string[] SplitN(string x, string delimiter, int n)
    {
        if (n == 0)
            return [];

        var parts = string.IsNullOrEmpty(delimiter) ? [.. x.Select(p => p.ToString())] : x.Split(delimiter);

        if (n > 0)
            return n > parts.Length ? parts : parts[..n];

        n *= -1;
        Array.Reverse(parts);

        return n > parts.Length ? parts : parts[..n];
    }
}