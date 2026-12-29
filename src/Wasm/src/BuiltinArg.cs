using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text.Json.Nodes;

using OpaDotNet.Wasm.Rego;

namespace OpaDotNet.Wasm;

/// <summary>
/// Represents built-in function argument.
/// </summary>
[PublicAPI]
public class BuiltinArg
{
    private readonly JsonSerializerOptions _jsonOptions;

    private readonly Lazy<JsonNode?> _raw;

    private readonly Lazy<JsonNode?> _rawJson;

    private readonly Lazy<RegoValue> _value;

    // Rego text of the argument.
    private readonly Lazy<string> _rawString;

    private readonly Lazy<string> _rawJsonString;

    internal BuiltinArg(Func<RegoValueFormat, string> getArg, JsonSerializerOptions jsonOptions)
    {
        ArgumentNullException.ThrowIfNull(getArg);

        _rawString = new(() => getArg(RegoValueFormat.Value));
        _rawJsonString = new(() => getArg(RegoValueFormat.Json));

        _jsonOptions = jsonOptions;

        _raw = new(() => JsonNode.Parse(RegoValueHelper.JsonFromRegoValue(_rawString.Value)));
        _rawJson = new(() => JsonNode.Parse(_rawJsonString.Value));
        _value = new(() => RegoValue.Parse(_rawString.Value));
    }

    /// <summary>
    /// JSON with REGO sets specific patches.
    /// </summary>
    /// <remarks>
    /// Sets are represented as <c>[{"__rego_set":[...]}]</c>. It's not converted back to a set if returned from a built-in.
    /// </remarks>
    public JsonNode? Raw => _raw.Value;

    /// <summary>
    /// Raw JSON with REGO sets serialized as arrays.
    /// </summary>
    public JsonNode? RawJson => _rawJson.Value;

    internal RegoValue Value => _value.Value;

    internal string RawJsonString => _rawJsonString.Value;

    /// <summary>
    /// Converts built-in function argument in JSON format to the specified type.
    /// </summary>
    /// <param name="format">Value type JSON.</param>
    /// <typeparam name="T">Target type.</typeparam>
    public T As<T>(RegoValueFormat format = RegoValueFormat.Json) where T : notnull
    {
        var result = AsOrNull<T>(null, format);

        if (result == null)
            throw new OpaEvaluationException("Argument is null");

        return result;
    }

    internal T AsValue<T>(RegoValueFormat format = RegoValueFormat.Json) where T : unmanaged
    {
        var val = format == RegoValueFormat.Value ? Raw : RawJson;

        try
        {
            return val switch
            {
                null => throw new OpaBuiltinException(OpaBuiltinException.Type, $"Expected {typeof(T)} but got null"),
                JsonValue jv => jv.GetValue<T>(),
                _ => throw new OpaBuiltinException(OpaBuiltinException.Type, $"Expected {typeof(T)} but got object"),
            };
        }
        catch (InvalidOperationException ex)
        {
            throw new OpaBuiltinException(OpaBuiltinException.Type, ex.Message);
        }
    }

    /// <summary>
    /// Reads integer number. Like in OPA, numbers without a fractional part (e.g. <c>1.0</c>) are integers too.
    /// </summary>
    internal int AsInteger(int position)
    {
        if (RawJson is not JsonValue jv || jv.GetValueKind() != JsonValueKind.Number)
            throw new OpaBuiltinException(OpaBuiltinException.Type, $"Operand {position} must be number");

        if (!decimal.TryParse(RawJsonString, NumberStyles.Float, CultureInfo.InvariantCulture, out var result)
            || !decimal.IsInteger(result)
            || result is < int.MinValue or > int.MaxValue)
        {
            throw new OpaBuiltinException(OpaBuiltinException.Type, $"Operand {position} must be integer number");
        }

        return (int)result;
    }

    private static MethodInfo _getValue = typeof(JsonValue).GetMethod(nameof(JsonValue.GetValue))!;

    private static readonly ConcurrentDictionary<Type, MethodInfo> GetValueCache = new();

    internal object? As(Type type, RegoValueFormat format = RegoValueFormat.Json)
    {
        var val = format == RegoValueFormat.Value ? Raw : RawJson;

        if (val == null)
            return null;

        if (val.GetType().IsAssignableTo(type))
            return val;

        if (val is JsonValue jv)
        {
            var fun = GetValueCache.GetOrAdd(type, _getValue.MakeGenericMethod(type));
            return fun.Invoke(jv, null);
        }

        return val.Deserialize(type, _jsonOptions);
    }

    internal int GetArgHashCode(RegoValueFormat format = RegoValueFormat.Json)
        => (format == RegoValueFormat.Value ? _rawString.Value : _rawJsonString.Value).GetHashCode();

    /// <summary>
    /// Converts built-in function argument in JSON format to the specified type.
    /// </summary>
    /// <param name="defaultValue">Value to return if built-in is null.</param>
    /// <param name="format">
    /// If <c>RegoValueFormat.Json</c> <see cref="RawJson"/> will be used as source for the conversion.
    /// If <c>RegoValueFormat.Value</c> <see cref="Raw"/> will be used as source for the conversion.
    /// </param>
    /// <typeparam name="T">Target type.</typeparam>
    public T? AsOrNull<T>(Func<T>? defaultValue = null, RegoValueFormat format = RegoValueFormat.Json)
    {
        var val = format == RegoValueFormat.Value ? Raw : RawJson;

        return val switch
        {
            null => defaultValue != null ? defaultValue() : default,
            JsonValue jv => jv.GetValue<T>(),
            T t => t,
            _ => val.Deserialize<T>(_jsonOptions),
        };
    }
}