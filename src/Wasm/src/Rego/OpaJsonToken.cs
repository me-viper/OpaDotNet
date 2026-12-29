using System.Diagnostics;

namespace OpaDotNet.Wasm.Rego;

[DebuggerDisplay("{DebuggerDisplay,nq}")]
internal readonly ref struct OpaJsonToken(OpaJsonTokenType token, ReadOnlySpan<char> value)
{
    public OpaJsonToken(OpaJsonTokenType token) : this(token, ReadOnlySpan<char>.Empty)
    {
    }

    public ReadOnlySpan<char> Buf { get; } = value;

    public OpaJsonTokenType TokenType { get; } = token;

    internal string DebuggerDisplay => $"TokenType = {TokenType}, Value = {Buf.ToString()}";
}