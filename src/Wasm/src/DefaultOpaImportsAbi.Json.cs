using System.Text;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

using Json.Schema;

namespace OpaDotNet.Wasm;

public partial class DefaultOpaImportsAbi
{
    private static object?[] JsonVerifySchema(JsonNode? schema, JsonSerializerOptions options, out JsonSchema? result)
    {
        static object?[] Success() => [true, null];
        static object?[] Fail(string message) => [false, message];

        result = null;

        if (schema == null)
            return Success();

        try
        {
            string? schemaString;

            if (schema is JsonValue jv)
                jv.TryGetValue(out schemaString);
            else
                schemaString = schema.ToJsonString(options);

            if (string.IsNullOrWhiteSpace(schemaString))
                return Fail("Invalid schema");

            // Draft 2020-12 permits unknown keywords, matching OPA behavior.
            result = JsonSchema.FromText(schemaString, new BuildOptions { Dialect = Dialect.Draft202012 });

            return Success();
        }
        catch (JsonException ex)
        {
            return Fail(ex.Message);
        }
        catch (JsonSchemaException ex)
        {
            return Fail(ex.Message);
        }
    }

    private class JsonSchemaError
    {
        [JsonPropertyName("desc")]
        [UsedImplicitly]
        public string? Description { get; set; }

        [JsonPropertyName("error")]
        [UsedImplicitly]
        public string? Error { get; set; }

        [JsonPropertyName("field")]
        [UsedImplicitly]
        public string? Filed { get; set; }

        [JsonPropertyName("type")]
        [UsedImplicitly]
        public string? Type { get; set; }
    }

    private static object?[]? JsonMatchSchema(JsonNode? document, JsonNode? schema, JsonSerializerOptions options)
    {
        JsonNode? doc;

        if (document is not JsonValue jv)
        {
            if (document is not JsonObject)
                return null;

            doc = document;
        }
        else
        {
            if (!jv.TryGetValue<string>(out var s))
                return null;

            try
            {
                doc = JsonNode.Parse(s);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        if (doc == null)
            return null;

        static object?[] Success() => [true, Array.Empty<object>()];
        static object?[] Fail(params JsonSchemaError[] errors) => [false, errors];

        JsonVerifySchema(schema, options, out var sch);

        if (sch == null)
            throw new FormatException("Invalid json schema");

        var result = sch.Evaluate(JsonSerializer.SerializeToElement(document), new() { OutputFormat = OutputFormat.List });

        if (result.IsValid)
            return Success();

        var errors = new List<JsonSchemaError>();

        foreach (var detail in result.Details ?? [])
        {
            if (detail.IsValid)
                continue;

            var e = detail.Errors?.FirstOrDefault();

            if (e == null)
                continue;

            var err = new JsonSchemaError
            {
                Filed = detail.EvaluationPath.ToString(),
                Type = e.Value.Key,
                Error = e.Value.Value,
            };

            errors.Add(err);
        }

        return Fail(errors.ToArray());
    }

    [UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
    private class JsonMarshalOptions
    {
        [JsonPropertyName("pretty")]
        public bool? Pretty { get; set; }

        [JsonPropertyName("prefix")]
        public string Prefix { get; set; } = string.Empty;

        [JsonPropertyName("indent")]
        public string Indent { get; set; } = "\t";
    }

    private static string MarshalWithOptions(string x, JsonMarshalOptions opts)
    {
        if (opts.Pretty == false)
            return x;

        var doPretty = opts.Prefix != string.Empty || opts.Indent != "\t";

        if (!doPretty && opts.Pretty != true)
            return x;

        var result = new StringBuilder(x.Length);

        var bytes = Encoding.UTF8.GetBytes(x);
        var reader = new Utf8JsonReader(bytes);

        var indent = 0;
        var lastToken = JsonTokenType.None;

        if (!string.IsNullOrWhiteSpace(opts.Prefix))
            result.Append(opts.Prefix);

        while (reader.Read())
        {
            var doIndent = lastToken is not (JsonTokenType.PropertyName or JsonTokenType.None);
            var doComa = lastToken is not (JsonTokenType.StartArray or JsonTokenType.StartObject);

            if (reader.TokenType is JsonTokenType.EndArray or JsonTokenType.EndObject)
            {
                indent--;
                doComa = false;

                if (lastToken is JsonTokenType.StartArray or JsonTokenType.StartObject)
                    doIndent = false;
            }

            if (doIndent)
            {
                if (doComa)
                    result.Append(',');

                result.Append('\n');

                if (!string.IsNullOrWhiteSpace(opts.Prefix))
                    result.Append(opts.Prefix);

                for (var i = 0; i < indent; i++)
                    result.Append(opts.Indent);
            }

            switch (reader.TokenType)
            {
                case JsonTokenType.StartArray:
                    result.Append('[');
                    indent++;
                    break;
                case JsonTokenType.EndArray:
                    result.Append(']');
                    break;
                case JsonTokenType.StartObject:
                    result.Append('{');
                    indent++;
                    break;
                case JsonTokenType.EndObject:
                    result.Append('}');
                    break;
                case JsonTokenType.PropertyName:
                {
                    var v = Encoding.UTF8.GetString(reader.ValueSpan);
                    result.Append($"\"{v}\": ");
                    break;
                }
                case JsonTokenType.String:
                {
                    var v = Encoding.UTF8.GetString(reader.ValueSpan);
                    result.Append($"\"{v}\"");
                    break;
                }
                case JsonTokenType.False or JsonTokenType.True or JsonTokenType.Null or JsonTokenType.Number:
                {
                    var v = Encoding.UTF8.GetString(reader.ValueSpan);
                    result.Append(v);
                    break;
                }
            }

            lastToken = reader.TokenType;
        }

        return result.ToString();
    }

    // Order matters: '~' has to be escaped first, otherwise the one from "~1" is escaped again.
    private static string JsonPointerEscape(string token)
        => token.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
}