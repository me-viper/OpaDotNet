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

internal class RegoSetJsonConverter<T> : JsonConverter<RegoSet<T>>
{
    public override RegoSet<T>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        // Set is either [{"__rego_set":[...]}] or the inner {"__rego_set":[...]} object.
        if (reader.TokenType is not (JsonTokenType.StartArray or JsonTokenType.StartObject))
            return null;

        RegoSet<T>? result = null;

        var startDepth = reader.CurrentDepth;
        var propertyDepth = reader.TokenType == JsonTokenType.StartArray ? startDepth + 2 : startDepth + 1;

        // Reader must be left on the token that closes this value.
        while (reader.Read() && reader.CurrentDepth > startDepth)
        {
            if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != propertyDepth)
                continue;

            var isSet = reader.ValueTextEquals("__rego_set"u8);
            reader.Read();

            if (isSet && reader.TokenType == JsonTokenType.StartArray)
            {
                var ar = JsonSerializer.Deserialize<IEnumerable<T>>(ref reader, options);
                result = new RegoSet<T>(ar ?? []);
            }
            else
            {
                // Skip() throws when the JSON is read from a stream.
                reader.TrySkip();
            }
        }

        return result;
    }

    public override void Write(Utf8JsonWriter writer, RegoSet<T> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        writer.WriteStartObject();
        writer.WritePropertyName("__rego_set");
        writer.WriteStartArray();

        foreach (var e in value.Items)
        {
            var s = JsonSerializer.Serialize(e, options);
            writer.WriteRawValue(s);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.WriteEndArray();
    }
}