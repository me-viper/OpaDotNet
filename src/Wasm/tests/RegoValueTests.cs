using OpaDotNet.Wasm.Rego;

namespace OpaDotNet.Wasm.Tests;

public class RegoValueTests
{
    [Theory]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("-1.50e3")]
    [InlineData("""  "a\"\\\nб"  """, """ "a\"\\\nб" """)]
    [InlineData("[1, [], {}, set()]", "[1,[],{},set()]")]
    [InlineData("{ { .5 } }", "{{0.5}}")]
    [InlineData("""{{"a": -.5}: {1}}""", """{{"a":-0.5}:{1}}""")]
    [InlineData("""[{"__rego_set": [1]}]""", """[{"__rego_set":[1]}]""")]
    public void RoundTrip(string input, string? expected = null)
        => Assert.Equal((expected ?? input).Trim(), RegoValue.Parse(input).ToString());

    [Theory]
    [InlineData("1", "1.0", true)]
    [InlineData("150", "1.5e2", true)]
    [InlineData("-0", "0", true)]
    [InlineData("1", "-1", false)]
    [InlineData("100000000000000000000000000000001", "100000000000000000000000000000002", false)]
    [InlineData("1", "\"1\"", false)]
    [InlineData("[1,2]", "[2,1]", false)]
    [InlineData("{1,2}", "{2,1.0}", true)]
    [InlineData("{1}", "[1]", false)]
    [InlineData("{}", "set()", false)]
    [InlineData("""{"a":{1},2:3}""", """{2:3,"a":{1}}""", true)]
    [InlineData("""{"1":2}""", "{1:2}", false)]
    public void Equality(string x, string y, bool expected)
    {
        var vx = RegoValue.Parse(x);
        var vy = RegoValue.Parse(y);

        Assert.Equal(expected, vx.Equals(vy));

        if (expected)
            Assert.Equal(vx.GetHashCode(), vy.GetHashCode());
    }

    [Theory]
    [InlineData("")]
    [InlineData("[1")]
    [InlineData("[1 2]")]
    [InlineData("{1]")]
    [InlineData("""{"a":1,2}""")]
    [InlineData("1 2")]
    public void Malformed(string input) => Assert.Throws<InvalidOperationException>(() => RegoValue.Parse(input));

    [Fact]
    public void MaxDepth()
    {
        Assert.Equal(Nested(64), RegoValue.Parse(Nested(64)).ToString());
        Assert.Throws<InvalidOperationException>(() => RegoValue.Parse(Nested(66)));

        static string Nested(int depth) => new string('[', depth) + new string(']', depth);
    }
}