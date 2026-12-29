using OpaDotNet.Wasm.Rego;

namespace OpaDotNet.Wasm.Tests;

public class RegoSetTests
{
    [Fact]
    public void SerializeSetOfAny()
    {
        var o = new object[] { "1", "2", new RegoSet<object>([3, 4]) };

        var opts = new JsonSerializerOptions
        {
            Converters = { RegoSetJsonConverterFactory.Instance },
        };

        var s = JsonSerializer.Serialize(new RegoSet<object>(o), opts);
        Assert.Equal("""{"1","2",{3,4}}""", s);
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
        Assert.Equal("""{"1","2"}""", s);
    }

    [Fact]
    public void SerializeEmptySet()
    {
        var opts = new JsonSerializerOptions
        {
            Converters = { RegoSetJsonConverterFactory.Instance },
        };

        Assert.Equal("""{"a":set()}""", JsonSerializer.Serialize(new { a = new RegoSet<int>([]) }, opts));
    }
}