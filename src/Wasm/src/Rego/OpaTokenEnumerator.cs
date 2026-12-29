using System.Diagnostics;

namespace OpaDotNet.Wasm.Rego;

/// <summary>
/// Splits text returned by <c>opa_value_dump</c> into tokens.
/// </summary>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
internal ref struct OpaTokenEnumerator
{
    public const int MaxDepth = 64;

    private readonly ReadOnlySpan<char> _source;

    // Everything after the current token.
    private ReadOnlySpan<char> _json;

    private OpaJsonToken _token;

    public readonly OpaJsonToken Current => _token;

    public readonly int Position => _source.Length - _json.Length;

    private string DebuggerDisplay => $"{_token.DebuggerDisplay}, Pos = {Position}";

    // ReSharper disable once ConvertToPrimaryConstructor
    public OpaTokenEnumerator(ReadOnlySpan<char> json)
    {
        _json = json;
        _source = json;
        _token = new(OpaJsonTokenType.Eof);
    }

    public bool MoveNext()
    {
        var token = ReadToken(ref _json);

        if (token.TokenType == OpaJsonTokenType.Eof)
            return false;

        _token = token;
        return true;
    }

    /// <summary>
    /// Checks if the current '{' starts an object and not a set. Object keys can be of any type, e.g. {["a"]: 1}.
    /// </summary>
    public readonly bool IsObject()
    {
        var json = _json;
        var first = ReadToken(ref json);

        if (first.TokenType == OpaJsonTokenType.ObjectEnd)
            return true;

        SkipValue(ref json, first.TokenType);

        return ReadToken(ref json).TokenType == OpaJsonTokenType.Colon;
    }

    // Skips the rest of the value which starts with the specified token.
    private readonly void SkipValue(scoped ref ReadOnlySpan<char> json, OpaJsonTokenType first)
    {
        var depth = 0;

        for (var type = first; type != OpaJsonTokenType.Eof; type = ReadToken(ref json).TokenType)
        {
            if (type is OpaJsonTokenType.ArrayStart or OpaJsonTokenType.ObjectStart)
            {
                if (++depth > MaxDepth)
                    throw new InvalidOperationException($"Maximum depth {MaxDepth} reached");
            }
            else if (type is OpaJsonTokenType.ArrayEnd or OpaJsonTokenType.ObjectEnd)
                depth--;

            if (depth <= 0)
                return;
        }
    }

    // Reads the next token and removes it from the json together with the leading whitespace.
    private readonly OpaJsonToken ReadToken(scoped ref ReadOnlySpan<char> json)
    {
        json = json.TrimStart();

        if (json.IsEmpty)
            return new(OpaJsonTokenType.Eof);

        switch (json[0])
        {
            case 'n' when json.StartsWith("null"):
                return Take(ref json, OpaJsonTokenType.Null, 4);
            case 't' when json.StartsWith("true"):
                return TakeValue(ref json, OpaJsonTokenType.Value, 4);
            case 'f' when json.StartsWith("false"):
                return TakeValue(ref json, OpaJsonTokenType.Value, 5);
            case 's' when json.StartsWith("set()"):
                return Take(ref json, OpaJsonTokenType.EmptySet, 5);
            case '"':
                return ReadString(ref json);
            case '{':
                return Take(ref json, OpaJsonTokenType.ObjectStart);
            case '}':
                return Take(ref json, OpaJsonTokenType.ObjectEnd);
            case '[':
                return Take(ref json, OpaJsonTokenType.ArrayStart);
            case ']':
                return Take(ref json, OpaJsonTokenType.ArrayEnd);
            case ',':
                return Take(ref json, OpaJsonTokenType.Coma);
            case ':':
                return Take(ref json, OpaJsonTokenType.Colon);

            // Rego keeps number literals as written, so numbers can start with '.' (e.g. .5).
            case '-' or '.':
            case var ch when char.IsDigit(ch):
                return ReadNumber(ref json);
            default:
                throw new InvalidOperationException($"Unexpected symbol {json[0]} at pos {_source.Length - json.Length}");
        }
    }

    private static OpaJsonToken Take(scoped ref ReadOnlySpan<char> json, OpaJsonTokenType type, int length = 1)
    {
        json = json[length..];
        return new(type);
    }

    private static OpaJsonToken TakeValue(scoped ref ReadOnlySpan<char> json, OpaJsonTokenType type, int length)
    {
        var value = json[..length];
        json = json[length..];
        return new(type, value);
    }

    private readonly OpaJsonToken ReadString(scoped ref ReadOnlySpan<char> json)
    {
        // json[0] is '"'
        var pos = 1;
        var escaping = false;

        foreach (var ch in json[1..])
        {
            switch (ch)
            {
                // Escaped backslash doesn't escape the next character.
                case '\\' when !escaping:
                    escaping = true;
                    break;
                case '"' when !escaping:
                    var value = json[1..pos];
                    json = json[(pos + 1)..];
                    return new(OpaJsonTokenType.String, value);
                default:
                    escaping = false;
                    break;
            }

            pos++;
        }

        throw new InvalidOperationException($"Invalid string at pos {_source.Length - json.Length + pos}");
    }

    private static readonly char[] ValidDigitChars = ['e', 'E', '.', '-', '+'];

    private static OpaJsonToken ReadNumber(scoped ref ReadOnlySpan<char> json)
    {
        var pos = 0;

        foreach (var ch in json)
        {
            var isDigit = false;

            if (char.IsDigit(ch))
            {
                pos++;
                continue;
            }

            foreach (var vdc in ValidDigitChars)
            {
                if (vdc == ch)
                {
                    pos++;
                    isDigit = true;
                    break;
                }
            }

            if (!isDigit)
                break;
        }

        return TakeValue(ref json, OpaJsonTokenType.Value, pos);
    }
}