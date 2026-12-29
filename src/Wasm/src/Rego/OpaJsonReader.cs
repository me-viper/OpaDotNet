using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace OpaDotNet.Wasm.Rego;

internal ref struct OpaJsonReader
{
    public const int MaxDepth = 64;

    private OpaTokenEnumerator _enumerator;

    private int _depth;

    private InObjectStack _objStack;

    // ReSharper disable once ConvertToPrimaryConstructor
    public OpaJsonReader(ReadOnlySpan<char> json)
    {
        _enumerator = new(json);
    }

    public OpaJsonToken Token { get; private set; }

    private bool IsInArray() => _objStack[_depth] == ObjectType.Array;

    private bool IsInObject() => _objStack[_depth] == ObjectType.Object;

    private bool IsInSet() => _objStack[_depth] == ObjectType.Set;

    private void EnterObject(ObjectType type)
    {
        if (_depth >= MaxDepth)
            throw new InvalidOperationException($"Maximum depth {MaxDepth} reached");

        _objStack[++_depth] = type;
    }

    private ObjectType LeaveObject()
    {
        if (_depth == 0)
            throw new InvalidOperationException($"Unexpected {Token.TokenType}");

        var result = _objStack[_depth];
        _objStack[_depth] = ObjectType.None;
        _depth--;
        return result;
    }

    public bool Read()
    {
        if (IsInArray())
        {
            if (!ReadArray())
                return false;
        }
        else if (IsInSet())
        {
            if (!ReadSet())
                return false;
        }
        else if (IsInObject())
        {
            if (!ReadObject())
                return false;
        }
        else
        {
            if (!_enumerator.MoveNext())
                return false;

            if (_enumerator.Current.TokenType is OpaJsonTokenType.Colon or OpaJsonTokenType.Coma)
            {
                if (!_enumerator.MoveNext())
                    return false;
            }

            Token = _enumerator.Current;
        }

        if (Token.TokenType == OpaJsonTokenType.ArrayStart)
        {
            // Special case when set is represented by the: [{"__rego_set":[1, 2, ...]}] array.
            if (_enumerator.IsSetMarker(out var isEmpty))
            {
                // We are here: -->[<--{"__rego_set":[1, 2, ...]}]
                // We want to be here: [{"__rego_set":-->[<--1, 2, ...]}]
                SkipUntilOrFail(OpaJsonTokenType.ArrayStart);

                if (isEmpty)
                {
                    SkipUntilOrFail(OpaJsonTokenType.ArrayEnd);
                    SkipUntilOrFail(OpaJsonTokenType.ArrayEnd);
                    Token = new(OpaJsonTokenType.EmptySet);

                    return true;
                }

                EnterObject(ObjectType.Set);
                Token = new(OpaJsonTokenType.SetStart);

                return true;
            }

            EnterObject(ObjectType.Array);
            return true;
        }

        if (Token.TokenType == OpaJsonTokenType.ObjectStart)
        {
            var next = _enumerator.PeekNext();

            // Empty object: {}
            if (next.TokenType == OpaJsonTokenType.ObjectEnd)
            {
                EnterObject(ObjectType.Object);
                return true;
            }

            if (next.TokenType != OpaJsonTokenType.String)
            {
                EnterObject(ObjectType.Set);
                Token = new(OpaJsonTokenType.SetStart, Token.Buf);
                return true;
            }

            if (_enumerator.PeekNext(2).TokenType == OpaJsonTokenType.Colon)
                EnterObject(ObjectType.Object);
            else
            {
                EnterObject(ObjectType.Set);
                Token = new(OpaJsonTokenType.SetStart, Token.Buf);
            }

            return true;
        }

        if (Token.TokenType == OpaJsonTokenType.ArrayEnd)
        {
            var o = LeaveObject();

            if (o == ObjectType.Set)
            {
                Token = new(OpaJsonTokenType.SetEnd, Token.Buf);

                // We are here: [{"__rego_set":[1, 2, ...-->]<--}]
                // We want to be here: [{"__rego_set":[1, 2, ...]}-->]<--
                SkipUntilOrFail(OpaJsonTokenType.ArrayEnd);
            }

            return true;
        }

        if (Token.TokenType == OpaJsonTokenType.ObjectEnd)
        {
            var o = LeaveObject();

            if (o == ObjectType.Set)
                Token = new(OpaJsonTokenType.SetEnd, Token.Buf);

            return true;
        }

        return true;
    }

    private void SkipUntilOrFail(OpaJsonTokenType token)
    {
        while (_enumerator.MoveNext())
        {
            if (_enumerator.Current.TokenType == token)
                return;
        }

        throw new InvalidOperationException("Unexpected end of json");
    }

    private void MoveNextOrFail()
    {
        if (!_enumerator.MoveNext())
            throw new InvalidOperationException("Unexpected end of json");
    }

    private bool ReadArray()
    {
        if (!_enumerator.MoveNext())
            return false;

        if (_enumerator.Current.TokenType == OpaJsonTokenType.ArrayEnd)
        {
            Token = _enumerator.Current;
            return true;
        }

        while (true)
        {
            if (_enumerator.Current.TokenType is OpaJsonTokenType.Colon or OpaJsonTokenType.Coma)
            {
                MoveNextOrFail();
                continue;
            }

            Token = _enumerator.Current;
            return true;
        }
    }

    private bool ReadSet()
    {
        if (!_enumerator.MoveNext())
            return false;

        if (_enumerator.Current.TokenType == OpaJsonTokenType.ObjectEnd)
        {
            Token = new(OpaJsonTokenType.ObjectEnd);
            return true;
        }

        while (true)
        {
            if (_enumerator.Current.TokenType is OpaJsonTokenType.Colon or OpaJsonTokenType.Coma)
            {
                MoveNextOrFail();
                continue;
            }

            Token = _enumerator.Current;
            return true;
        }
    }

    private bool ReadObject()
    {
        if (!_enumerator.MoveNext())
            return false;

        if (_enumerator.Current.TokenType == OpaJsonTokenType.ObjectEnd)
        {
            Token = _enumerator.Current;
            return true;
        }

        var readingProperty = false;

        if (_enumerator.Current.TokenType == OpaJsonTokenType.String)
        {
            var nextToken = _enumerator.PeekNext();

            if (nextToken.TokenType == OpaJsonTokenType.Colon)
                readingProperty = true;
        }

        while (true)
        {
            if (_enumerator.Current.TokenType == OpaJsonTokenType.Colon)
            {
                MoveNextOrFail();
                readingProperty = false;
                continue;
            }

            if (_enumerator.Current.TokenType == OpaJsonTokenType.Coma)
            {
                MoveNextOrFail();
                readingProperty = true;
                continue;
            }

            if (readingProperty)
            {
                Token = new(OpaJsonTokenType.PropertyName, _enumerator.Current.Buf);
                return true;
            }

            Token = _enumerator.Current;
            return true;
        }
    }

    private enum ObjectType : short
    {
        None,
        Array,
        Object,
        Set,
    }

    // Element 0 is the top level, outside of any object.
    [InlineArray(MaxDepth + 1)]
    private struct InObjectStack
    {
        private ObjectType _el0;
    }

    [DebuggerDisplay("{DebuggerDisplay,nq}")]
    private ref struct OpaTokenEnumerator
    {
        private readonly int _length;

        // Everything after the current token.
        private ReadOnlySpan<char> _json;

        private OpaJsonToken _token;

        public OpaJsonToken Current => _token;

        private string DebuggerDisplay => $"{_token.DebuggerDisplay}, Pos = {_length - _json.Length}";

        // ReSharper disable once ConvertToPrimaryConstructor
        public OpaTokenEnumerator(ReadOnlySpan<char> json)
        {
            _json = json;
            _length = json.Length;
            _token = new(OpaJsonTokenType.Eof);
        }

        public readonly OpaJsonToken PeekNext(int n = 1)
        {
            var json = _json;
            var token = _token;

            for (var i = 0; i < n; i++)
                token = ReadToken(ref json);

            return token;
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
        /// Checks if the current '[' starts exactly the [{"__rego_set":[...]}] array. Anything else is ordinary data, which
        /// can have "__rego_set" key as well.
        /// </summary>
        public readonly bool IsSetMarker(out bool isEmpty)
        {
            isEmpty = false;
            var json = _json;

            if (ReadToken(ref json).TokenType != OpaJsonTokenType.ObjectStart)
                return false;

            if (ReadToken(ref json) is not { TokenType: OpaJsonTokenType.String, Buf: "__rego_set" })
                return false;

            if (ReadToken(ref json).TokenType != OpaJsonTokenType.Colon)
                return false;

            if (ReadToken(ref json).TokenType != OpaJsonTokenType.ArrayStart)
                return false;

            isEmpty = true;

            for (var depth = 1; depth > 0;)
            {
                switch (ReadToken(ref json).TokenType)
                {
                    case OpaJsonTokenType.Eof:
                        return false;
                    case OpaJsonTokenType.ArrayStart or OpaJsonTokenType.ObjectStart:
                        depth++;
                        isEmpty = false;
                        break;
                    case OpaJsonTokenType.ArrayEnd or OpaJsonTokenType.ObjectEnd:
                        depth--;
                        break;
                    default:
                        isEmpty = false;
                        break;
                }
            }

            return ReadToken(ref json).TokenType == OpaJsonTokenType.ObjectEnd
                && ReadToken(ref json).TokenType == OpaJsonTokenType.ArrayEnd;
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
                    throw new InvalidOperationException($"Unexpected symbol {json[0]} at pos {_length - json.Length}");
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

            throw new InvalidOperationException($"Invalid string at pos {_length - json.Length + pos}");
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
}