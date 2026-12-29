using System.Text.Json.Serialization;

namespace OpaDotNet.Wasm.Rego;

internal class RegoSetJsonConverterFactory : JsonConverterFactory
{
    public static RegoSetJsonConverterFactory Instance { get; } = new();

    public override bool CanConvert(Type typeToConvert)
    {
        if (!typeToConvert.IsGenericType)
            return false;

        return typeToConvert.GetGenericTypeDefinition() == typeof(RegoSet<>);
    }

    public override JsonConverter? CreateConverter(Type typeToConvert, JsonSerializerOptions options)
    {
        var wrappedType = typeToConvert.GetGenericArguments()[0];

        var t = typeof(RegoSetJsonConverter<>).MakeGenericType(wrappedType);
        var converter = (JsonConverter?)Activator.CreateInstance(t);

        return converter;
    }
}

/// <summary>
/// Writes sets as Rego text, so the result can be parsed only by <c>opa_value_parse</c>.
/// </summary>
internal class RegoSetJsonConverter<T> : JsonConverter<RegoSet<T>>
{
    public override RegoSet<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => throw new NotSupportedException();

    public override void Write(Utf8JsonWriter writer, RegoSet<T> value, JsonSerializerOptions options)
    {
        if (value.Items.Count == 0)
        {
            writer.WriteRawValue("set()", true);
            return;
        }

        var items = value.Items.Select(p => JsonSerializer.Serialize(p, options));
        writer.WriteRawValue($"{{{string.Join(',', items)}}}", true);
    }
}