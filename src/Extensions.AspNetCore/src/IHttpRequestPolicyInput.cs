using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

using Microsoft.AspNetCore.Http;

namespace OpaDotNet.Extensions.AspNetCore;

/// <summary>
/// Connection details available to the policy.
/// </summary>
[PublicAPI]
public interface IConnectionInput
{
    /// <summary>
    /// IP address of the client, mapped to IPv4.
    /// </summary>
    string? RemoteIpAddress { get; }

    /// <summary>
    /// IP address of the client, mapped to IPv6.
    /// </summary>
    string? RemoteIpAddressV6 { get; }

    /// <summary>
    /// Port of the client.
    /// </summary>
    int RemotePort { get; }

    /// <summary>
    /// IP address of the server, mapped to IPv4.
    /// </summary>
    string? LocalIpAddress { get; }

    /// <summary>
    /// IP address of the server, mapped to IPv6.
    /// </summary>
    string? LocalIpAddressV6 { get; }

    /// <summary>
    /// Port of the server.
    /// </summary>
    int LocalPort { get; }

    /// <summary>
    /// Client certificate in PEM format, or <c>null</c> if the client didn't provide it.
    /// </summary>
    string? ClientCertificatePem { get; }
}

/// <summary>
/// User claim available to the policy.
/// </summary>
/// <param name="Type">Claim type.</param>
/// <param name="Value">Claim value. If it's a valid JSON array, it's passed to the policy as an array instead of a string.</param>
[PublicAPI]
[JsonConverter(typeof(ClaimPolicyInputJsonSerializer))]
public record ClaimPolicyInput(string Type, string Value);

internal class ClaimPolicyInputJsonSerializer : JsonConverter<ClaimPolicyInput>
{
    public override ClaimPolicyInput Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        throw new NotSupportedException("Deserialization is not supported");
    }

    public override void Write(Utf8JsonWriter writer, ClaimPolicyInput value, JsonSerializerOptions options)
    {
        var typeProp = options.PropertyNamingPolicy?.ConvertName(nameof(ClaimPolicyInput.Type)) ?? nameof(ClaimPolicyInput.Type);
        var valProp = options.PropertyNamingPolicy?.ConvertName(nameof(ClaimPolicyInput.Value)) ?? nameof(ClaimPolicyInput.Value);

        writer.WriteStartObject();
        writer.WriteString(typeProp, value.Type);
        writer.WritePropertyName(valProp);

        if (TryGetJsonArray(value.Value, out var array))
            writer.WriteRawValue(array, true);
        else
            writer.WriteStringValue(value.Value);

        writer.WriteEndObject();
    }

    private static bool TryGetJsonArray(string value, [MaybeNullWhen(false)] out byte[] array)
    {
        array = null;

        if (!value.StartsWith('['))
            return false;

        var bytes = Encoding.UTF8.GetBytes(value);

        try
        {
            using var _ = JsonDocument.Parse(bytes);
        }
        catch (JsonException)
        {
            // Regular text which starts with a bracket, e.g. '[admin] John'.
            return false;
        }

        array = bytes;
        return true;
    }
}

/// <summary>
/// HTTP request details passed to the policy as <c>input</c>.
/// </summary>
[PublicAPI]
public interface IHttpRequestPolicyInput
{
    /// <summary>
    /// HTTP method.
    /// </summary>
    string Method { get; }

    /// <summary>
    /// URL scheme, e.g. <c>https</c>.
    /// </summary>
    string Scheme { get; }

    /// <summary>
    /// Value of the <c>Host</c> header. Can include the port.
    /// </summary>
    string Host { get; }

    /// <summary>
    /// Base path of the application.
    /// </summary>
    string? PathBase { get; }

    /// <summary>
    /// Request path without <see cref="PathBase"/>.
    /// </summary>
    string? Path { get; }

    /// <summary>
    /// Raw query string, including the leading <c>?</c>.
    /// </summary>
    string? QueryString { get; }

    /// <summary>
    /// Parsed query string.
    /// </summary>
    IQueryCollection Query { get; }

    /// <summary>
    /// Request protocol, e.g. <c>HTTP/1.1</c>.
    /// </summary>
    string Protocol { get; }

    /// <summary>
    /// Connection details.
    /// </summary>
    IConnectionInput Connection { get; }

    /// <summary>
    /// Request headers allowed by <see cref="OpaAuthorizationOptions.AllowedHeaders"/>.
    /// </summary>
    IDictionary<string, string?> Headers { get; }

    /// <summary>
    /// User claims. Empty unless <see cref="OpaAuthorizationOptions.IncludeClaimsInHttpRequest"/> is <c>true</c>.
    /// </summary>
    IEnumerable<ClaimPolicyInput> Claims { get; }

    /// <summary>
    /// Creates policy input from the HTTP request.
    /// </summary>
    /// <param name="request">HTTP request.</param>
    /// <param name="includedHeaders">Regular expressions matching names of the headers to include.</param>
    /// <param name="claims">User claims to include.</param>
    /// <returns>Policy input.</returns>
    static IHttpRequestPolicyInput Build(
        HttpRequest request,
        IReadOnlySet<string> includedHeaders,
        IEnumerable<Claim>? claims)
    {
        return new HttpRequestPolicyInput(request, includedHeaders, claims);
    }
}