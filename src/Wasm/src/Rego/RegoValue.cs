using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json.Serialization;

namespace OpaDotNet.Wasm.Rego;

/// <summary>
/// Kinds of values, sorted the way OPA compares them.
/// </summary>
internal enum RegoValueKind
{
    Null,
    Boolean,
    Number,
    String,
    Array,
    Object,
    Set,
}

/// <summary>
/// Immutable Rego value. Unlike JSON, it supports sets and object keys of any type.
/// </summary>
[JsonConverter(typeof(RegoValueJsonConverter))]
internal sealed class RegoValue : IEquatable<RegoValue>
{
    private static readonly JsonSerializerOptions StringOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly RegoValue Null = new(RegoValueKind.Null, "null");

    private readonly string _text;

    // Numbers which are written differently can be equal, e.g. 1 and 1.0.
    private readonly string _comparableText;

    private RegoValue(RegoValueKind kind, string text)
    {
        Kind = kind;
        _text = text;
        _comparableText = kind == RegoValueKind.Number ? NormalizeNumber(text) : text;
    }

    public RegoValue(ImmutableList<RegoValue> items) : this(RegoValueKind.Array, string.Empty)
    {
        Items = items;
    }

    public RegoValue(ImmutableDictionary<RegoValue, RegoValue> properties) : this(RegoValueKind.Object, string.Empty)
    {
        Properties = properties;
    }

    public RegoValue(ImmutableHashSet<RegoValue> members) : this(RegoValueKind.Set, string.Empty)
    {
        Members = members;
    }

    public RegoValueKind Kind { get; }

    /// <summary>
    /// Elements of an array.
    /// </summary>
    public ImmutableList<RegoValue> Items { get; } = [];

    /// <summary>
    /// Properties of an object.
    /// </summary>
    public ImmutableDictionary<RegoValue, RegoValue> Properties { get; } = ImmutableDictionary<RegoValue, RegoValue>.Empty;

    /// <summary>
    /// Elements of a set.
    /// </summary>
    public ImmutableHashSet<RegoValue> Members { get; } = [];

    /// <summary>
    /// Unescaped string or literal of a number, boolean or null.
    /// </summary>
    public string Text => _text;

    public static RegoValue FromString(string value) => new(RegoValueKind.String, value);

    public static RegoValue FromNumber(int value) => new(RegoValueKind.Number, value.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// Parses text returned by <c>opa_value_dump</c>.
    /// </summary>
    public static RegoValue Parse(ReadOnlySpan<char> text)
    {
        var reader = new OpaJsonReader.OpaTokenEnumerator(text);
        MoveNext(ref reader);
        var result = Read(ref reader, 0);

        if (reader.MoveNext())
            throw new InvalidOperationException($"Unexpected {reader.Current.TokenType} at pos {reader.Position}");

        return result;
    }

    private static void MoveNext(ref OpaJsonReader.OpaTokenEnumerator reader)
    {
        if (!reader.MoveNext())
            throw new InvalidOperationException("Unexpected end of value");
    }

    // Reads the value which starts with the current token.
    private static RegoValue Read(ref OpaJsonReader.OpaTokenEnumerator reader, int depth)
    {
        if (depth > OpaJsonReader.MaxDepth)
            throw new InvalidOperationException($"Maximum depth {OpaJsonReader.MaxDepth} reached");

        var token = reader.Current;

        switch (token.TokenType)
        {
            case OpaJsonTokenType.Null:
                return Null;

            case OpaJsonTokenType.Value when token.Buf is "true" or "false":
                return new(RegoValueKind.Boolean, token.Buf.ToString());

            case OpaJsonTokenType.Value:
                return new(RegoValueKind.Number, AddLeadingZero(token.Buf.ToString()));

            case OpaJsonTokenType.String:
                return FromString(JsonSerializer.Deserialize<string>($"\"{token.Buf}\"")!);

            case OpaJsonTokenType.EmptySet:
                return new(ImmutableHashSet<RegoValue>.Empty);

            case OpaJsonTokenType.ArrayStart:
                return new(ReadAll(ref reader, OpaJsonTokenType.ArrayEnd, depth).ToImmutableList());

            case OpaJsonTokenType.ObjectStart when reader.IsObject():
                return ReadObject(ref reader, depth);

            case OpaJsonTokenType.ObjectStart:
                return new(ReadAll(ref reader, OpaJsonTokenType.ObjectEnd, depth).ToImmutableHashSet());

            default:
                throw new InvalidOperationException($"Unexpected {token.TokenType} at pos {reader.Position}");
        }
    }

    private static List<RegoValue> ReadAll(ref OpaJsonReader.OpaTokenEnumerator reader, OpaJsonTokenType end, int depth)
    {
        var result = new List<RegoValue>();
        MoveNext(ref reader);

        while (reader.Current.TokenType != end)
        {
            result.Add(Read(ref reader, depth + 1));
            MoveToNextItem(ref reader, end);
        }

        return result;
    }

    private static RegoValue ReadObject(ref OpaJsonReader.OpaTokenEnumerator reader, int depth)
    {
        var result = ImmutableDictionary.CreateBuilder<RegoValue, RegoValue>();
        MoveNext(ref reader);

        while (reader.Current.TokenType != OpaJsonTokenType.ObjectEnd)
        {
            var key = Read(ref reader, depth + 1);
            MoveNext(ref reader);

            if (reader.Current.TokenType != OpaJsonTokenType.Colon)
                throw new InvalidOperationException($"Expected ':' at pos {reader.Position}");

            MoveNext(ref reader);
            result[key] = Read(ref reader, depth + 1);
            MoveToNextItem(ref reader, OpaJsonTokenType.ObjectEnd);
        }

        return new(result.ToImmutable());
    }

    private static void MoveToNextItem(ref OpaJsonReader.OpaTokenEnumerator reader, OpaJsonTokenType end)
    {
        MoveNext(ref reader);

        if (reader.Current.TokenType == OpaJsonTokenType.Coma)
            MoveNext(ref reader);
        else if (reader.Current.TokenType != end)
            throw new InvalidOperationException($"Expected ',' at pos {reader.Position}");
    }

    // Rego number literals can omit the leading zero (.5, -.5), but they can't be parsed back.
    private static string AddLeadingZero(string number) => number switch
    {
        ['.', ..] => "0" + number,
        ['-', '.', ..] => "-0" + number[1..],
        _ => number,
    };

    // Returns the same text for equal numbers without losing precision: 1.50, 15e-1 => 15e-1.
    private static string NormalizeNumber(string number)
    {
        var isNegative = number.StartsWith('-');
        var mantissa = isNegative ? number[1..] : number;
        var exponent = 0L;
        var exponentPos = mantissa.IndexOfAny(['e', 'E']);

        if (exponentPos >= 0)
        {
            if (!long.TryParse(
                mantissa.AsSpan(exponentPos + 1),
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out exponent
                ))
            {
                throw new FormatException($"Exponent of {number} is out of range");
            }

            mantissa = mantissa[..exponentPos];
        }

        var dotPos = mantissa.IndexOf('.', StringComparison.Ordinal);

        if (dotPos >= 0)
        {
            exponent -= mantissa.Length - dotPos - 1;
            mantissa = mantissa.Remove(dotPos, 1);
        }

        mantissa = mantissa.TrimStart('0');

        if (mantissa.Length == 0)
            return "0";

        var digits = mantissa.TrimEnd('0');
        exponent += mantissa.Length - digits.Length;

        return string.Create(CultureInfo.InvariantCulture, $"{(isNegative ? "-" : string.Empty)}{digits}e{exponent}");
    }

    /// <summary>
    /// Compares numbers of any size without losing precision.
    /// </summary>
    public static int CompareNumbers(RegoValue x, RegoValue y)
    {
        var (signX, digitsX, magnitudeX) = Split(x._comparableText);
        var (signY, digitsY, magnitudeY) = Split(y._comparableText);

        if (signX != signY || signX == 0)
            return signX.CompareTo(signY);

        // There are no leading or trailing zeros, so digits can be compared as text.
        var result = magnitudeX != magnitudeY
            ? magnitudeX.CompareTo(magnitudeY)
            : string.CompareOrdinal(digitsX, digitsY);

        return signX * result;

        // Number is 0.{digits} * 10^magnitude.
        static (int Sign, string Digits, long Magnitude) Split(string number)
        {
            if (number is "0")
                return (0, string.Empty, 0);

            var sign = number.StartsWith('-') ? -1 : 1;
            var parts = number.TrimStart('-').Split('e');

            return (sign, parts[0], parts[0].Length + long.Parse(parts[1], CultureInfo.InvariantCulture));
        }
    }

    public bool Equals(RegoValue? other)
    {
        if (ReferenceEquals(this, other))
            return true;

        if (other == null || Kind != other.Kind)
            return false;

        return Kind switch
        {
            RegoValueKind.Array => Items.SequenceEqual(other.Items),
            RegoValueKind.Set => Members.SetEquals(other.Members),
            RegoValueKind.Object => Properties.Count == other.Properties.Count
                && Properties.All(p => other.Properties.TryGetValue(p.Key, out var value) && p.Value.Equals(value)),
            _ => string.Equals(_comparableText, other._comparableText, StringComparison.Ordinal),
        };
    }

    public override bool Equals(object? obj) => Equals(obj as RegoValue);

    public override int GetHashCode()
    {
        var result = HashCode.Combine(Kind, _comparableText);

        foreach (var item in Items)
            result = HashCode.Combine(result, item);

        // Order of set elements and object properties doesn't matter.
        var unordered = 0;

        foreach (var member in Members)
            unordered ^= member.GetHashCode();

        foreach (var (key, value) in Properties)
            unordered ^= HashCode.Combine(key, value);

        return HashCode.Combine(result, unordered);
    }

    /// <summary>
    /// Returns text which can be parsed by <c>opa_value_parse</c>.
    /// </summary>
    public override string ToString()
    {
        var result = new StringBuilder();
        Write(result);
        return result.ToString();
    }

    private void Write(StringBuilder result)
    {
        switch (Kind)
        {
            case RegoValueKind.String:
                result.Append(JsonSerializer.Serialize(_text, StringOptions));
                break;

            case RegoValueKind.Array:
                WriteAll(result, '[', Items, ']');
                break;

            case RegoValueKind.Set when Members.IsEmpty:
                result.Append("set()");
                break;

            case RegoValueKind.Set:
                WriteAll(result, '{', Members, '}');
                break;

            case RegoValueKind.Object:
                result.Append('{');
                var separator = string.Empty;

                foreach (var (key, value) in Properties)
                {
                    result.Append(separator);
                    key.Write(result);
                    result.Append(':');
                    value.Write(result);
                    separator = ",";
                }

                result.Append('}');
                break;

            default:
                result.Append(_text);
                break;
        }
    }

    private static void WriteAll(StringBuilder result, char start, IEnumerable<RegoValue> items, char end)
    {
        result.Append(start);
        var separator = string.Empty;

        foreach (var item in items)
        {
            result.Append(separator);
            item.Write(result);
            separator = ",";
        }

        result.Append(end);
    }
}

/// <summary>
/// Writes values as Rego text, so the result can be parsed only by <c>opa_value_parse</c>.
/// </summary>
internal sealed class RegoValueJsonConverter : JsonConverter<RegoValue>
{
    public override RegoValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => throw new NotSupportedException();

    public override void Write(Utf8JsonWriter writer, RegoValue value, JsonSerializerOptions options)
        => writer.WriteRawValue(value.ToString(), true);
}