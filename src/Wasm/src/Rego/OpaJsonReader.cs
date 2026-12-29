using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace OpaDotNet.Wasm.Rego;

internal ref struct OpaJsonReader
{
    public const int MaxDepth = 64;

    private OpaTokenEnumerator _enumerator;

    private int _depth;

    private InObjectStack _objStack;

    private const int KeysChecked = -1;

    // Positions of the first key of every open object.
    private ObjectStartStack _objStart;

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
            if (_enumerator.IsObject())
            {
                EnterObject(ObjectType.Object);
                _objStart[_depth] = _enumerator.Position;
            }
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

        switch (_enumerator.Current.TokenType)
        {
            case OpaJsonTokenType.ObjectEnd:
                Token = _enumerator.Current;
                return true;

            case OpaJsonTokenType.Colon:
                MoveNextOrFail();
                Token = _enumerator.Current;
                return true;

            case OpaJsonTokenType.Coma:
                MoveNextOrFail();
                break;
        }

        if (_enumerator.Current.TokenType != OpaJsonTokenType.String && _objStart[_depth] != KeysChecked)
        {
            // Keys of different types can become the same string, e.g. {1: "a", "1": "b"}.
            _enumerator.EnsureUniqueKeys(_objStart[_depth]);
            _objStart[_depth] = KeysChecked;
        }

        Token = new(OpaJsonTokenType.PropertyName, _enumerator.ReadKey());
        return true;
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

    [InlineArray(MaxDepth + 1)]
    private struct ObjectStartStack
    {
        private int _el0;
    }

    [DebuggerDisplay("{DebuggerDisplay,nq}")]
    private ref struct OpaTokenEnumerator
    {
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

        /// <summary>
        /// Reads the object key which starts with the current token.
        /// </summary>
        public ReadOnlySpan<char> ReadKey() => ReadKey(ref _json, _token);

        public readonly void EnsureUniqueKeys(int start)
        {
            var json = _source[start..];
            var keys = new HashSet<string>(StringComparer.Ordinal);

            while (true)
            {
                var key = ReadKey(ref json, ReadToken(ref json)).ToString();

                if (!keys.Add(key))
                    throw new InvalidOperationException($"Object has several keys which are the same as a string: \"{key}\"");

                if (ReadToken(ref json).TokenType != OpaJsonTokenType.Colon)
                    throw new InvalidOperationException($"Expected ':' after the key \"{key}\"");

                SkipValue(ref json, ReadToken(ref json).TokenType);

                if (ReadToken(ref json).TokenType != OpaJsonTokenType.Coma)
                    return;
            }
        }

        private readonly ReadOnlySpan<char> ReadKey(scoped ref ReadOnlySpan<char> json, OpaJsonToken token)
        {
            switch (token.TokenType)
            {
                case OpaJsonTokenType.String:
                    return token.Buf;
                case OpaJsonTokenType.Null:
                    return "null";
                case OpaJsonTokenType.Value:
                    return RegoValueHelper.JsonKeyFromRegoValue(token.Buf);
                case OpaJsonTokenType.EmptySet:
                    return "[]";
                case OpaJsonTokenType.ArrayStart or OpaJsonTokenType.ObjectStart:
                    // The bracket is a single character, already removed from the json.
                    var start = _source.Length - json.Length - 1;
                    SkipValue(ref json, token.TokenType);
                    return RegoValueHelper.JsonKeyFromRegoValue(_source[start..(_source.Length - json.Length)]);
                default:
                    throw new InvalidOperationException(
                        $"Unexpected {token.TokenType} at pos {_source.Length - json.Length}"
                        );
            }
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
}