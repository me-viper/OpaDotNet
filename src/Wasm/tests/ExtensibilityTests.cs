using System.Text;
using System.Text.Json.Nodes;

using OpaDotNet.Compilation.Abstractions;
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
    public void UpdateDataInvalidPath(params string[] path)
    {
        using var engine = CreateV13(NestedData);
        var feature = GetUpdateFeature(engine);

        Assert.Throws<OpaEvaluationException>(() => feature.UpdateDataPath("{\"a\":[1]}", path));
        AssertData(NestedData, engine);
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
    public void RemoveDataEmptyPath()
    {
        using var engine = CreateV13(NestedData);
        var feature = GetUpdateFeature(engine);

        Assert.Throws<OpaEvaluationException>(() => feature.RemoveDataPath([]));

        AssertUsable(engine, feature);
    }

    // Returns data one byte at a time.
    private sealed class SlowStream(byte[] data) : MemoryStream(data)
    {
        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(1, buffer.Length)]);

        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(1, count));
    }

    public static TheoryData<string, string> MalformedData()
    {
        var result = new TheoryData<string, string>();

        foreach (var policy in new[] { "simple-1.2.wasm", "simple-1.3.wasm" })
        {
            foreach (var json in new[] { "{oops", "{\"world\":", "[1", "text", " " })
                result.Add(policy, json);
        }

        return result;
    }

    [Theory]
    [MemberData(nameof(MalformedData))]
    public void SetMalformedData(string policy, string json)
    {
        using var wasm = File.OpenRead(Path.Combine(BasePath, policy));
        using var engine = (OpaWasmEvaluator)OpaWasmEvaluatorFactory.Create(wasm);
        var input = new { message = "world" };

        void SetStream()
        {
            using var ms = new MemoryStream(Encoding.UTF8.GetBytes(json));
            engine.SetDataFromStream(ms);
        }

        Action[] setters =
        [
            () => engine.SetDataFromRawJson(json),
            () => engine.SetDataFromBytes(Encoding.UTF8.GetBytes(json)),
            SetStream,
        ];

        foreach (var setter in setters)
        {
            engine.SetDataFromRawJson(NestedData);
            Assert.True(engine.EvaluatePredicate(input).Result);

            Assert.Throws<OpaEvaluationException>(setter);
            Assert.False(engine.EvaluatePredicate(input).Result);

            // Repeated failure.
            Assert.Throws<OpaEvaluationException>(setter);
        }

        engine.SetDataFromRawJson(NestedData);
        Assert.True(engine.EvaluatePredicate(input).Result);

        if (engine.TryGetFeature<IUpdateDataFeature>(out var feature))
            AssertUsable(engine, feature);
    }

    [Theory]
    [InlineData("simple-1.2.wasm")]
    [InlineData("simple-1.3.wasm")]
    public void SetEmptyData(string policy)
    {
        using var wasm = File.OpenRead(Path.Combine(BasePath, policy));
        using var engine = (OpaWasmEvaluator)OpaWasmEvaluatorFactory.Create(wasm);
        var input = new { message = "world" };

        Action[] setters =
        [
            () => engine.SetDataFromRawJson(string.Empty),
            () => engine.SetDataFromBytes([]),
            () => engine.SetDataFromStream(null),
            () => engine.SetDataFromStream(Stream.Null),
            () => engine.SetData<object>(null),
        ];

        foreach (var setter in setters)
        {
            engine.SetDataFromRawJson(NestedData);
            Assert.True(engine.EvaluatePredicate(input).Result);

            setter();
            Assert.False(engine.EvaluatePredicate(input).Result);
            Assert.False(engine.EvaluatePredicate(input).Result);
        }

        engine.SetDataFromRawJson(NestedData);
        Assert.True(engine.EvaluatePredicate(input).Result);

        if (engine.TryGetFeature<IUpdateDataFeature>(out var feature))
            AssertUsable(engine, feature);
    }

    [Fact]
    public void SetDataFromSlowStream()
    {
        using var engine = CreateV13(null);
        using var stream = new SlowStream(Encoding.UTF8.GetBytes(NestedData));

        engine.SetDataFromStream(stream);

        AssertData(NestedData, engine);
    }

    [Fact]
    public void BundleWithMalformedData()
    {
        using var bundle = new MemoryStream();

        using (var writer = new BundleWriter(bundle))
        {
            writer.WriteFile(Path.Combine(BasePath, "simple-1.3.wasm"), "policy.wasm");
            writer.WriteEntry("{oops", "data.json");
        }

        bundle.Seek(0, SeekOrigin.Begin);

        using var factory = new OpaBundleEvaluatorFactory(bundle);
        Assert.Throws<OpaEvaluationException>(() => factory.Create());
    }
}