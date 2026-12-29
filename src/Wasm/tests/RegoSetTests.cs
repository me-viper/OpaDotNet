using System.Text;
using System.Text.Json.Nodes;

using OpaDotNet.Wasm.Rego;

namespace OpaDotNet.Wasm.Tests;

public class RegoSetTests
{
    public static IEnumerable<object[]> RegoValueTestCases()
    {
        yield return
        [
            """[{"__rego_set":["1","2",[{"__rego_set":[3,4]}]]}]""",
            """{"1","2",{3,4}}""",
        ];
        yield return
        [
            """[{"__rego_set":[]}]""",
            """set()""",
        ];
        yield return
        [
            """[{"__rego_set":[1,{"a":"b"}]}]""",
            """{1,{"a":"b"}}""",
        ];
        yield return
        [
            """[{"__rego_set":[1,[2,3]]}]""",
            """{1,[2,3]}""",
        ];
        yield return
        [
            """[{"__rego_set":[1,{"a":[{"__rego_set":["y","z"]}]}]}]""",
            """{1,{"a":{"y","z"}}}""",
        ];
        yield return
        [
            """[1,2]""",
            """[1,2]""",
        ];
        yield return
        [
            """{}""",
            """{}""",
        ];
        yield return
        [
            """{"foo":{}}""",
            """{"foo":{}}""",
        ];
        yield return
        [
            """{"foo":{"a":1}}""",
            """{"foo":{"a":1}}""",
        ];
        yield return
        [
            """[{"__rego_set":[[{"__rego_set":["a","b"]}]]}]""",
            """{{"a","b"}}""",
        ];

        // yield return new object[]
        // {
        //     """[{"__rego_set":[1, {"a":{"__rego_set":["y","z"]}}]}]""",
        //     """{1, {"a":{"y","z"}}}""",
        // };
    }

    [Theory]
    [MemberData(nameof(RegoValueTestCases))]
    public void ToRegoValue(string input, string expected)
    {
        var result = RegoValueHelper.JsonToRegoValue(input);
        Assert.Equal(expected, result);
    }

    [Theory]
    [MemberData(nameof(RegoValueTestCases))]
    public void FromRegoValue(string expected, string input)
    {
        var result = RegoValueHelper.JsonFromRegoValue(input);
        Assert.Equal(expected, result);
    }

    // Rego keeps number literals as written; JSON needs the leading zero.
    [Theory]
    [InlineData("[0.0, 100.0, .0]", "[0.0,100.0,0.0]")]
    [InlineData("[-.5, .5e3, -.0]", "[-0.5,0.5e3,-0.0]")]
    [InlineData("{.5}", """[{"__rego_set":[0.5]}]""")]
    [InlineData("""{"a": -.5}""", """{"a":-0.5}""")]
    public void FromRegoValueLeadingDotNumbers(string input, string expected)
    {
        var result = RegoValueHelper.JsonFromRegoValue(input);
        Assert.Equal(expected, result);
        Assert.NotNull(JsonNode.Parse(result));
    }

    // Only the exact [{"__rego_set":[...]}] shape is a set, anything else is data which happens to have the same key.
    [Theory]
    [InlineData("""[{"__rego_set":1}]""")]
    [InlineData("""[[{"__rego_set":1}],[2]]""")]
    [InlineData("""[{"__rego_set":{"x":[1]}}]""")]
    [InlineData("""[{"__rego_set":[1],"b":2}]""")]
    [InlineData("""[{"__rego_set":[],"b":2}]""")]
    [InlineData("""[{"__rego_set":[1]},2]""")]
    [InlineData("""[{"b":2,"__rego_set":[1]}]""")]
    [InlineData("""{"__rego_set":[1]}""")]
    public void NotSetMarker(string input)
    {
        Assert.Equal(input, RegoValueHelper.JsonToRegoValue(input));
        Assert.Equal(input, RegoValueHelper.JsonFromRegoValue(input));
        Assert.False(JsonNode.Parse(input).IsRegoSet());
    }

    [Theory]
    [InlineData("""[{"__rego_set"}]""", """[[{"__rego_set":["__rego_set"]}]]""")]
    [InlineData("""[{"__rego_set",[1]}]""", """[[{"__rego_set":["__rego_set",[1]]}]]""")]
    public void SetContainsMarkerString(string input, string expected)
        => Assert.Equal(expected, RegoValueHelper.JsonFromRegoValue(input));

    [Theory]
    [InlineData("""[ { "a" : 1 } , { "b" : "x" } ]""", """[{"a":1},{"b":"x"}]""")]
    [InlineData("[\n  {\n    \"name\": 1\n  }\n]", """[{"name":1}]""")]
    [InlineData("""{"name" : 1}""", """{"name":1}""")]
    [InlineData(" 1 ", "1")]
    [InlineData("[1]\r\n", "[1]")]
    [InlineData("""[ { "__rego_set" : [ 1, [ 2 ] ] } ]""", "{1,[2]}")]
    [InlineData("""[{"__rego_set": []}]""", "set()")]
    [InlineData("""[ { "__rego_set" : [ ] } ]""", "set()")]
    [InlineData("""[{"__rego_set":[[ { "__rego_set" : [ ] } ]]}]""", "{set()}")]
    public void ToRegoValueWhitespace(string input, string expected)
        => Assert.Equal(expected, RegoValueHelper.JsonToRegoValue(input));

    // Same keys as in JSON returned by OPA.
    [Theory]
    [InlineData("""{1:"a"}""", """{"1":"a"}""")]
    [InlineData("""{ 1 : "a", "b" : {2} }""", """{"1":"a","b":[{"__rego_set":[2]}]}""")]
    [InlineData("""{"b":2,1:"a"}""", """{"b":2,"1":"a"}""")]
    [InlineData("""{-.5:1}""", """{"-0.5":1}""")]
    [InlineData("""{null:1,true:2,false:3}""", """{"null":1,"true":2,"false":3}""")]
    [InlineData("""{set():1}""", """{"[]":1}""")]
    [InlineData("""{{}:1}""", """{"{}":1}""")]
    [InlineData("""{{"a", 1}:1}""", """{"[\"a\",1]":1}""")]
    [InlineData("""{"x":1,["a", {2}]:{"y":3}}""", """{"x":1,"[\"a\",[2]]":{"y":3}}""")]
    [InlineData("""{{"a": 1}:1}""", """{"{\"a\":1}":1}""")]
    [InlineData("""{["a\"\\\n"]:1}""", """{"[\"a\\\"\\\\\\n\"]":1}""")]
    [InlineData("""{{1:2}:3}""", """{"{\"1\":2}":3}""")]
    [InlineData("""{{1:"a"},{2:"b"}}""", """[{"__rego_set":[{"1":"a"},{"2":"b"}]}]""")]
    [InlineData("""{{1,2},{3}}""", """[{"__rego_set":[[{"__rego_set":[1,2]}],[{"__rego_set":[3]}]]}]""")]
    public void NonStringKeys(string input, string expected)
    {
        var result = RegoValueHelper.JsonFromRegoValue(input);
        Assert.Equal(expected, result);
        Assert.NotNull(JsonNode.Parse(result));
    }

    [Theory]
    [InlineData("""{1:"a","1":"b"}""")]
    [InlineData("""{"1":"b","c":{"d":[1]},1:"a"}""")]
    [InlineData("""{null:1,"null":2}""")]
    [InlineData("""{["a"]:1,{"a"}:2}""")]
    [InlineData("""{["a"]:1,"[\"a\"]":2}""")]
    [InlineData("""[{"x":{1:"a","1":"b"}}]""")]
    [InlineData("""{{1:"a","1":"b"}:1}""")]
    public void NonStringKeysClash(string input)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => RegoValueHelper.JsonFromRegoValue(input));
        Assert.Contains("several keys", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MaxDepth()
    {
        var max = Nested(OpaJsonReader.MaxDepth);
        Assert.Equal(max, RegoValueHelper.JsonToRegoValue(max));

        var ex = Assert.Throws<InvalidOperationException>(() => RegoValueHelper.JsonToRegoValue(Nested(OpaJsonReader.MaxDepth + 1))
            );

        Assert.Contains("Maximum depth", ex.Message, StringComparison.Ordinal);

        static string Nested(int depth) => new string('[', depth) + new string(']', depth);
    }

    [Fact]
    public void SerializeSetOfAny()
    {
        var o = new object[] { "1", "2", new RegoSet<object>([3, 4]) };

        var opts = new JsonSerializerOptions
        {
            Converters = { RegoSetJsonConverterFactory.Instance },
        };

        var s = JsonSerializer.Serialize(new RegoSet<object>(o), opts);
        Assert.Equal("""[{"__rego_set":["1","2",[{"__rego_set":[3,4]}]]}]""", s);
    }

    [Fact]
    public void SerializeSetOfStrings()
    {
        var o = new RegoSet<string>(["1", "2"]);

        var opts = new JsonSerializerOptions
        {
            Converters = { RegoSetJsonConverterFactory.Instance },
        };

        var s = JsonSerializer.Serialize(o, opts);
        Assert.Equal("""[{"__rego_set":["1","2"]}]""", s);
    }

    [Fact]
    public void Deserialize()
    {
        var s = "{\"1\",\"2\",{3,4}}";

        var opts = new JsonSerializerOptions
        {
            Converters = { RegoSetJsonConverterFactory.Instance },
        };

        var result = JsonSerializer.Deserialize<RegoSet<JsonNode>>(RegoValueHelper.JsonFromRegoValue(s), opts);

        Assert.NotNull(result);
        Assert.Collection(
            result.Items,
            p => Assert.Equal("1", p.AsValue().GetValue<string>()),
            p => Assert.Equal("2", p.AsValue().GetValue<string>()),
            p =>
            {
                Assert.True(p.IsRegoSet());

                p.TryGetRegoSet<int>(out var set, opts);

                Assert.NotNull(set);
                Assert.Collection(
                    set.Items,
                    pp => Assert.Equal(3, pp),
                    pp => Assert.Equal(4, pp)
                    );
            }
            );
    }

    [Fact]
    public void DeserializeNestedSets()
    {
        var opts = new JsonSerializerOptions
        {
            Converters = { RegoSetJsonConverterFactory.Instance },
        };

        var json = RegoValueHelper.JsonFromRegoValue("{{1, 2}, set(), {3}}");
        var result = JsonSerializer.Deserialize<RegoSet<RegoSet<int>>>(json, opts);

        Assert.NotNull(result);
        Assert.Collection(
            result.Items,
            p => Assert.Equal([1, 2], p.Items),
            p => Assert.Empty(p.Items),
            p => Assert.Equal([3], p.Items)
            );
    }

    [Fact]
    public async Task DeserializeSetsInObject()
    {
        var opts = new JsonSerializerOptions
        {
            Converters = { RegoSetJsonConverterFactory.Instance },
            DefaultBufferSize = 1,
        };

        var json = """{"a":[{"__rego_set":[1,2]}],"b":{"x":{"y":[0]},"__rego_set":[3]},"c":[4],"d":[{"__rego_set":[5]}]}""";

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var streamResult = await JsonSerializer.DeserializeAsync<Dictionary<string, RegoSet<int>?>>(
            stream,
            opts,
            TestContext.Current.CancellationToken
            );

        AssertSets(JsonSerializer.Deserialize<Dictionary<string, RegoSet<int>?>>(json, opts));
        AssertSets(streamResult);

        static void AssertSets(Dictionary<string, RegoSet<int>?>? result)
        {
            Assert.NotNull(result);
            Assert.Equal([1, 2], result["a"]!.Items);
            Assert.Equal([3], result["b"]!.Items);
            Assert.Null(result["c"]);
            Assert.Equal([5], result["d"]!.Items);
        }
    }

    [Fact]
    public void DeserializeAsJsonNodes()
    {
        var s = "{1, 2, 3}";
        var json = RegoValueHelper.JsonFromRegoValue(s);
        var jsonArray = JsonNode.Parse(json)?.AsArray();

        Assert.NotNull(jsonArray);

        var result = jsonArray.TryGetRegoSet(out var set);

        Assert.True(result);
        Assert.NotNull(set);

        Assert.Collection(
            set.Items,
            p => Assert.Equal(1, p.GetValue<int>()),
            p => Assert.Equal(2, p.GetValue<int>()),
            p => Assert.Equal(3, p.GetValue<int>())
            );
    }

    [Theory]
    [InlineData("[1, 2]", false)]
    [InlineData("""{"a":1,"b":2}""", false)]
    [InlineData("""[{"__rego_set":[3,4]}]""", true)]
    [InlineData("""[[{"__rego_set":[3,4]}]]""", true)]
    [InlineData("""{"s":[{"__rego_set":[3,4]}]}""", true)]
    public void ContainsRegoSet(string json, bool expected)
    {
        var node = JsonNode.Parse(json);
        Assert.Equal(expected, node.ContainsRegoSet());
    }
}