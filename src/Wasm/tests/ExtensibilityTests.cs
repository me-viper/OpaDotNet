using System.Text.Json.Nodes;

using OpaDotNet.InternalTesting;
using OpaDotNet.Wasm.Features;
using OpaDotNet.Wasm.Internal;

namespace OpaDotNet.Wasm.Tests;

public class ExtensibilityTests : IAsyncLifetime
{
    private readonly ITestOutputHelper _output;

    private readonly ILoggerFactory _loggerFactory;

    private string BasePath { get; } = Path.Combine("TestData", "basics");

    public ExtensibilityTests(ITestOutputHelper output)
    {
        _output = output;
        _loggerFactory = new LoggerFactory([new XunitLoggerProvider(output)]);
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync()
    {
        _loggerFactory.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public void V12()
    {
        const string data = "{ \"world\": \"world\" }";
        var input = new { message = "world" };

        using var wasm = File.OpenRead(Path.Combine(BasePath, "simple-1.2.wasm"));
        using var engine = OpaWasmEvaluatorFactory.Create(wasm);

        Assert.Equal(new Version(1, 2), engine.AbiVersion);

        engine.SetDataFromRawJson(data);

        var result = engine.EvaluatePredicate(input);

        Assert.True(result.Result);

        var gotExtension = engine.TryGetFeature<IUpdateDataFeature>(out _);

        Assert.False(gotExtension);
    }

    [Fact]
    public void V13()
    {
        const string data = "{ \"world\": \"world\" }";
        var input = new { message = "world" };

        using var wasm = File.OpenRead(Path.Combine(BasePath, "simple-1.3.wasm"));
        using var engine = OpaWasmEvaluatorFactory.Create(wasm);

        Assert.Equal(new Version(1, 3), engine.AbiVersion);

        engine.SetDataFromRawJson(data);

        var result = engine.EvaluatePredicate(input);

        Assert.True(result.Result);

        var gotExtension = engine.TryGetFeature<IUpdateDataFeature>(out _);

        Assert.True(gotExtension);
    }

    [Theory]
    [InlineData("simple-1.2.wasm")]
    [InlineData("simple-1.3.wasm")]
    public void SetDataRepeatedly(string policy)
    {
        using var wasm = File.OpenRead(Path.Combine(BasePath, policy));
        using var engine = (OpaWasmEvaluator)OpaWasmEvaluatorFactory.Create(wasm);

        engine.SetDataFromRawJson("{\"world\":\"a\"}");
        Assert.True(engine.EvaluatePredicate(new { message = "a" }).Result);

        engine.SetDataFromRawJson("{\"world\":\"b\"}");
        Assert.True(engine.EvaluatePredicate(new { message = "b" }).Result);

        using (var ms = new MemoryStream("{\"world\":\"c\"}"u8.ToArray()))
            engine.SetDataFromStream(ms);

        Assert.True(engine.EvaluatePredicate(new { message = "c" }).Result);

        engine.SetData(new { world = "d" });
        Assert.True(engine.EvaluatePredicate(new { message = "d" }).Result);
        Assert.False(engine.EvaluatePredicate(new { message = "c" }).Result);
        Assert.Equal("{\"world\":\"d\"}", engine.DumpData());
    }

    [Fact]
    public void UpdateData()
    {
        const string data = "{\"world\":\"world\"}";
        var initialInput = new { message = "world" };

        using var wasm = File.OpenRead(Path.Combine(BasePath, "simple-1.3.wasm"));
        using var engine = (OpaWasmEvaluator)OpaWasmEvaluatorFactory.Create(wasm);

        Assert.Equal(new Version(1, 3), engine.AbiVersion);

        engine.SetDataFromRawJson(data);
        var initialData = engine.DumpData();
        Assert.Equal(data, initialData);

        var result1 = engine.EvaluatePredicate(initialInput);
        Assert.True(result1.Result);

        var gotExtension = engine.TryGetFeature<IUpdateDataFeature>(out var ext);
        Assert.True(gotExtension);
        Assert.NotNull(ext);

        ext.UpdateDataPath("\"new\"", ["world"]);
        var updatedData = engine.DumpData();
        Assert.Equal("{\"world\":\"new\"}", updatedData);

        var changedInput = new { message = "new" };
        var result2 = engine.EvaluatePredicate(changedInput);
        Assert.True(result2.Result);
    }

    [Fact]
    public void AddData()
    {
        const string data = "{\"world\":\"world\"}";
        var initialInput = new { message = "world" };

        using var wasm = File.OpenRead(Path.Combine(BasePath, "simple-1.3.wasm"));
        using var engine = (OpaWasmEvaluator)OpaWasmEvaluatorFactory.Create(wasm);

        Assert.Equal(new Version(1, 3), engine.AbiVersion);

        engine.SetDataFromRawJson(data);
        var initialData = engine.DumpData();
        Assert.Equal(data, initialData);

        var result1 = engine.EvaluatePredicate(initialInput);
        Assert.True(result1.Result);

        var gotExtension = engine.TryGetFeature<IUpdateDataFeature>(out var ext);
        Assert.True(gotExtension);
        Assert.NotNull(ext);

        ext.UpdateDataPath("{\"path\":\"world\"}", ["new"]);
        var updatedData = engine.DumpData();
        Assert.Equal("{\"new\":{\"path\":\"world\"},\"world\":\"world\"}", updatedData);

        var result2 = engine.EvaluatePredicate(initialInput);
        Assert.True(result2.Result);
    }

    [Fact]
    public void RemoveData()
    {
        const string data = "{\"new\":{\"path\":\"world\"},\"world\":\"world\"}";
        var initialInput = new { message = "world" };

        using var wasm = File.OpenRead(Path.Combine(BasePath, "simple-1.3.wasm"));
        using var engine = (OpaWasmEvaluator)OpaWasmEvaluatorFactory.Create(wasm);

        Assert.Equal(new Version(1, 3), engine.AbiVersion);

        engine.SetDataFromRawJson(data);
        var initialData = engine.DumpData();
        Assert.Equal(data, initialData);

        var result1 = engine.EvaluatePredicate(initialInput);
        Assert.True(result1.Result);

        var gotExtension = engine.TryGetFeature<IUpdateDataFeature>(out var ext);
        Assert.True(gotExtension);
        Assert.NotNull(ext);

        ext.RemoveDataPath(["new"]);
        var updatedData = engine.DumpData();
        Assert.Equal("{\"world\":\"world\"}", updatedData);

        var result2 = engine.EvaluatePredicate(initialInput);
        Assert.True(result2.Result);
    }

    private const string NestedData = """{"arr":[1,{"a":1}],"num":1,"obj":{"a":{"b":1}},"str":"s","world":"world"}""";

    private static OpaWasmEvaluator CreateV13(string? data)
    {
        using var wasm = File.OpenRead(Path.Combine("TestData", "basics", "simple-1.3.wasm"));
        var engine = (OpaWasmEvaluator)OpaWasmEvaluatorFactory.Create(wasm);

        if (data != null)
            engine.SetDataFromRawJson(data);

        return engine;
    }

    private static IUpdateDataFeature GetUpdateFeature(OpaWasmEvaluator engine)
    {
        Assert.True(engine.TryGetFeature<IUpdateDataFeature>(out var result));
        return result;
    }

    private static void AssertUsable(OpaWasmEvaluator engine, IUpdateDataFeature feature)
    {
        for (var i = 0; i < 10; i++)
        {
            feature.UpdateDataPath("""{"x":[1,2,3]}""", ["obj", "new", "value"]);
            Assert.True(engine.EvaluatePredicate(new { message = "world" }).Result);
            feature.RemoveDataPath(["obj", "new"]);
            Assert.True(engine.EvaluatePredicate(new { message = "world" }).Result);
        }

        AssertData(NestedData, engine);
    }

    private static void AssertData(string expected, OpaWasmEvaluator engine)
    {
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(engine.DumpData())),
            engine.DumpData()
            );
    }

    [Theory]
    [InlineData("num", "a")]
    [InlineData("str", "a")]
    [InlineData("arr", "0")]
    [InlineData("arr", "1", "a")]
    [InlineData("num", "a", "b")]
    [InlineData("obj", "a", "b", "c")]
    [InlineData]
    public void InvalidPath(params string[] path)
    {
        using var engine = CreateV13(NestedData);
        var feature = GetUpdateFeature(engine);

        Assert.Throws<OpaEvaluationException>(() => feature.RemoveDataPath(path));
        AssertData(NestedData, engine);

        Assert.Throws<OpaEvaluationException>(() => feature.UpdateDataPath("{\"a\":[1]}", path));
        AssertData(NestedData, engine);

        Assert.Throws<OpaEvaluationException>(() => feature.RemoveDataPath(path));
        AssertUsable(engine, feature);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("missing", "a", "b")]
    [InlineData("obj", "missing")]
    [InlineData("obj", "a", "missing", "b")]
    public void RemoveMissingPath(params string[] path)
    {
        using var engine = CreateV13(NestedData);
        var feature = GetUpdateFeature(engine);

        feature.RemoveDataPath(path);

        AssertUsable(engine, feature);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{oops")]
    [InlineData("text")]
    public void UpdateDataInvalidJson(string json)
    {
        using var engine = CreateV13(NestedData);
        var feature = GetUpdateFeature(engine);

        Assert.Throws<OpaEvaluationException>(() => feature.UpdateDataPath(json, ["obj", "a"]));

        AssertUsable(engine, feature);
    }

    [Fact]
    public void UpdateDataNull()
    {
        using var engine = CreateV13("{}");

        GetUpdateFeature(engine).UpdateDataPath("null", ["a"]);

        AssertData("""{"a":null}""", engine);
    }

    [Fact]
    public void UpdateDataWithoutData()
    {
        using var engine = CreateV13(null);
        var feature = GetUpdateFeature(engine);

        Assert.Throws<OpaEvaluationException>(() => feature.UpdateDataPath("1", ["a"]));
        Assert.Throws<OpaEvaluationException>(() => feature.RemoveDataPath(["a"]));

        engine.SetDataFromRawJson(NestedData);
        AssertUsable(engine, feature);

        engine.Reset();
        Assert.Throws<OpaEvaluationException>(() => feature.UpdateDataPath("1", ["a"]));
    }

    [Fact]
    public void RemoveDataNonObjectRoot()
    {
        using var engine = CreateV13("[1]");

        Assert.Throws<OpaEvaluationException>(() => GetUpdateFeature(engine).RemoveDataPath(["a"]));
        AssertData("[1]", engine);
    }

    [Fact]
    public void RemoveDataManyKeys()
    {
        var keys = Enumerable.Range(0, 1000).Select(p => $"ключ \"{p}\"").ToArray();
        var data = keys.ToDictionary(p => p, p => (object)new Dictionary<string, object> { [p] = 1, ["num"] = 1 });

        using var engine = CreateV13(JsonSerializer.Serialize(data));
        var feature = GetUpdateFeature(engine);

        foreach (var key in keys)
        {
            Assert.Throws<OpaEvaluationException>(() => feature.RemoveDataPath([key, "num", "a"]));
            feature.RemoveDataPath([key, key]);
        }

        AssertData(JsonSerializer.Serialize(keys.ToDictionary(p => p, _ => new { num = 1 })), engine);
    }
}