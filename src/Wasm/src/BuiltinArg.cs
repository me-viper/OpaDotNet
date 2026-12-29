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

    private readonly Lazy<JsonNode?> _rawJson;

    private readonly Lazy<RegoValue> _value;

    private readonly Lazy<string> _rawJsonString;

    internal BuiltinArg(Func<string> readValue, Func<string> readJson, JsonSerializerOptions jsonOptions)
    {
        ArgumentNullException.ThrowIfNull(readValue);
        ArgumentNullException.ThrowIfNull(readJson);

        _rawJsonString = new(readJson);

        _jsonOptions = jsonOptions;

        _rawJson = new(() => JsonNode.Parse(_rawJsonString.Value));
        _value = new(() => RegoValue.Parse(readValue()));
    }

    /// <summary>
    /// Raw JSON with REGO sets serialized as arrays.
    /// </summary>
    public JsonNode? RawJson => _rawJson.Value;

    internal RegoValue Value => _value.Value;

    internal string RawJsonString => _rawJsonString.Value;

    /// <summary>
    /// Converts built-in function argument in JSON format to the specified type.
    /// </summary>
    /// <typeparam name="T">Target type.</typeparam>
    public T As<T>() where T : notnull
    {
        var result = AsOrNull<T>();

        if (result == null)
            throw new OpaEvaluationException("Argument is null");

        return result;
    }

    internal T AsValue<T>() where T : unmanaged
    {
        var val = RawJson;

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

    internal object? As(Type type)
    {
        var val = RawJson;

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

    internal int GetArgHashCode()
        => _rawJsonString.Value.GetHashCode();

    /// <summary>
    /// Converts built-in function argument in JSON format to the specified type.
    /// </summary>
    /// <param name="defaultValue">Value to return if built-in is null.</param>
    /// <typeparam name="T">Target type.</typeparam>
    public T? AsOrNull<T>(Func<T>? defaultValue = null)
    {
        var val = RawJson;

        return val switch
        {
            null => defaultValue != null ? defaultValue() : default,
            JsonValue jv => jv.GetValue<T>(),
            T t => t,
            _ => val.Deserialize<T>(_jsonOptions),
        };
    }
}