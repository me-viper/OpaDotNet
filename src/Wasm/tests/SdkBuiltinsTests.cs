using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json.Nodes;

using OpaDotNet.Wasm.Builtins;
using OpaDotNet.Wasm.Tests.Common;

// ReSharper disable StringLiteralTypo

namespace OpaDotNet.Wasm.Tests;

public class SdkBuiltinsTests(ITestOutputHelper output) : SdkTestBase(output)
{
    [Theory]
    [InlineData("indexof_n(\"sad\", \"a\")", "[1]")]
    [InlineData("indexof_n(\"sadad\", \"a\")", "[1, 3]")]
    [InlineData("indexof_n(\"sad\", \"x\")", "[]")]
    public async Task StringsIndexOfN(string func, string expected)
    {
        var result = await RunTestCase(func, expected);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData("""sprintf("%s", ["hi!"])""", "\"hi!\"")]
    [InlineData("""sprintf("%s", [10])""", "\"10\"")]
    [InlineData(
        """sprintf("%s", [[1, "hi", 3]])""",
        """
        "[1, \"hi\", 3]"
        """
        )]
    [InlineData("""sprintf("%s", [{1,2,3}])""", "\"{1, 2, 3}\"")]
    [InlineData(
        """sprintf("%s", [{"a": 1, "b": "b", "c": true}])""",
        """
        "{\"a\": 1, \"b\": \"b\", \"c\": true}"
        """
        )]
    [InlineData("""sprintf("%v", [{1: 7}])""", "\"{1: 7}\"")]
    [InlineData(
        """sprintf("%v", [{"1": "b", 1: "a", {2, 1}: {[]: null}}])""",
        """
        "{1: \"a\", \"1\": \"b\", {1, 2}: {[]: null}}"
        """
        )]
    [InlineData(
        """sprintf("%v %v", [[{"__rego_set": [1]}], {100000000000000000000000000000002, 100000000000000000000000000000001}])""",
        """
        "[{\"__rego_set\": [1]}] {100000000000000000000000000000001, 100000000000000000000000000000002}"
        """
        )]
    [InlineData("""sprintf("%d", [10])""", "\"10\"")]
    [InlineData("""sprintf("%b", [3])""", "\"11\"")]
    [InlineData("""sprintf("%10b", [3])""", "\"        11\"")]
    [InlineData("""sprintf("%x", [11])""", "\"b\"")]
    [InlineData("""sprintf("%e", [123.456])""", "\"1.234560e+002\"")]
    [InlineData("""sprintf("%E", [123.456])""", "\"1.234560E+002\"")]
    [InlineData("""sprintf("%f", [123.456])""", "\"123.456000\"")]
    [InlineData("""sprintf("%F", [123.456])""", "\"123.456000\"")]
    [InlineData("""sprintf("%g", [123.456])""", "\"123.456\"")]
    [InlineData("""sprintf("%G", [123.456])""", "\"123.456\"")]
    [InlineData("""sprintf("%.0f", [123.456])""", "\"123\"")]
    [InlineData("""sprintf("%10.3f", [123.456])""", "\"   123.456\"")]
    [InlineData("""sprintf("%s %d", ["hi", 1])""", "\"hi 1\"")]
    public async Task Sprintf(string func, string expected)
    {
        var result = await RunTestCase(func, expected);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData("""sprintf("%s", ["hi&bye"])""", "\"hi&bye\"")]
    public async Task SprintfJsonEncoding(string func, string expected)
    {
        var opts = new WasmPolicyEngineOptions
        {
            SerializationOptions = new()
            {
                PropertyNameCaseInsensitive = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            }
        };

        var result = await RunTestCase(func, expected, options: opts);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData("strings.any_prefix_match([\"aaa\", \"bbb\", \"ccc\"], [\"bb\"])", "true")]
    [InlineData("strings.any_prefix_match([\"aaa\", \"bbb\", \"ccc\"], [\"xx\", \"yy\", \"cc\"])", "true")]
    [InlineData("strings.any_prefix_match([\"aaa\", \"bbb\", \"ccc\"], [\"xx\"])", "false")]
    public async Task StringsAnyPrefixMatch(string func, string expected)
    {
        var result = await RunTestCase(func, expected);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData("""strings.any_suffix_match(["saaa", "sbbb", "sccc"], ["bb"])""", "true")]
    [InlineData("""strings.any_suffix_match(["saaa", "sbbb", "sccc"], ["xx", "yy", "cc"])""", "true")]
    [InlineData("""strings.any_suffix_match(["saaa", "sbbb", "sccc"], ["xx"])""", "false")]
    public async Task StringsAnySuffixMatch(string func, string expected)
    {
        var result = await RunTestCase(func, expected);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData("""strings.count("qqqq", "q")""", 4)]
    [InlineData("""strings.count("cheese", "e")""", 3)]
    [InlineData("""strings.count("hello hello hello world", "hello")""", 3)]
    [InlineData("""strings.count("dummy", "x")""", 0)]
    public async Task StringsCount(string func, int expected)
    {
        var result = await RunTestCase(func, expected.ToString());
        Assert.True(result.Assert);
    }

    private class TimeImports(ITestOutputHelper output) : TestImportsAbi(output)
    {
        protected override DateTimeOffset Now()
        {
            return new DateTimeOffset(2023, 6, 5, 14, 27, 39, TimeSpan.Zero);
        }
    }

    [Theory]
    [InlineData("time.add_date(1672575347000000000, 1, 2, 3)", "1709554547000000000")]
    [InlineData("time.clock(1709554547000000000)", "[12, 15, 47]")]
    [InlineData("time.date(1709554547000000000)", "[2024, 3, 4]")]
    [InlineData("time.now_ns()", "1685975259000000000")]
    [InlineData("time.diff(1687527385064073200, 1672575347000000000)", "[0, 5, 22, 1, 20, 38]")]
    [InlineData("time.weekday(1687527385064073200)", "\"Friday\"")]
    public async Task Time(string func, string expected)
    {
        var opts = new WasmPolicyEngineOptions
        {
            SerializationOptions = DefaultJsonOptions,
        };

        opts.ConfigureBuiltins(p => p.DefaultBuiltins = new TimeImports(Output));

        var result = await RunTestCase(func, expected, false, opts);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData("time.format(1707133074028819500)", "\"2024-02-05T11:37:54.0288195Z\"")]
    [InlineData("time.format(1670006453141828752)", "\"2022-12-02T18:40:53.141828752Z\"")]
    [InlineData("""time.format([1707133074028819500, "America/New_York"])""", "\"2024-02-05T06:37:54.0288195-05:00\"")]
    [InlineData("""time.format([1707133074028819500, "EST", "RFC822"])""", "\"05 Feb 24 06:37 EST\"")]
    [InlineData("""time.format([1707133074028819500, "UTC", "06 01 02"])""", "\"24 02 05\"")]
    [InlineData("""time.format([1707133074028819500, "", "06 01 02"])""", "\"24 02 05\"")]
    public async Task TimeFormat(string func, string expected)
    {
        var opts = new WasmPolicyEngineOptions
        {
            SerializationOptions = DefaultJsonOptions,
        };

        opts.ConfigureBuiltins(p => p.DefaultBuiltins = new TimeImports(Output));

        var result = await RunTestCase(func, expected, false, opts);
        Assert.True(result.Assert);
    }

    [Fact]
    public async Task TimeFormatLocalTimeZone()
    {
        var localTz = TimeZoneInfo.Local;
        var func = """time.format([1707133074028819500, "Local", "-07"])""";
        var sign = localTz.BaseUtcOffset.Hours >= 0 ? "+" : "-";
        var expected = $"\"{sign}{localTz.BaseUtcOffset.Hours:00}\"";

        var opts = new WasmPolicyEngineOptions
        {
            SerializationOptions = DefaultJsonOptions,
        };

        opts.ConfigureBuiltins(p => p.DefaultBuiltins = new TimeImports(Output));

        var result = await RunTestCase(func, expected, false, opts);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData("""time.parse_ns("Mon Jan _2 15:04:05.000000 2006", "Thu Feb  4 21:00:57,123450 2010")""", "1265317257123450000")]
    [InlineData("""time.parse_ns("RFC3339", "2010-02-04T21:00:57.12345Z")""", "1265317257123450000")]
    public async Task TimeParse(string func, string expected)
    {
        var opts = new WasmPolicyEngineOptions
        {
            SerializationOptions = DefaultJsonOptions,
        };

        opts.ConfigureBuiltins(p => p.DefaultBuiltins = new TimeImports(Output));

        var result = await RunTestCase(func, expected, false, opts);
        Assert.True(result.Assert);
    }

    private class TimeNowImports : TestImportsAbi
    {
        public TimeNowImports(ITestOutputHelper output) : base(output)
        {
            var now = (new DateTimeOffset(2023, 6, 5, 14, 27, 39, TimeSpan.Zero).Ticks - DateTimeOffset.UnixEpoch.Ticks) * 100;
            CacheGetOrAddValue("time.now_ns", () => now);
        }
    }

    [Theory]
    [InlineData("time.now_ns()", "1685975259000000000")]
    public async Task TimeNow(string func, string expected)
    {
        var opts = new WasmPolicyEngineOptions
        {
            SerializationOptions = DefaultJsonOptions,
        };

        opts.ConfigureBuiltins(p => p.DefaultBuiltins = new TimeImports(Output));

        var result = await RunTestCase(func, expected, false, opts);
        Assert.True(result.Assert);
    }

    [Fact]
    public async Task TimeNowIsUtc()
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var result = await RunTestCase("time.clock(time.now_ns())[0]", nowUtc.Hour.ToString());
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData("""time.parse_duration_ns("-10s")""", "-10000000000")]
    [InlineData("""time.parse_duration_ns("1µs")""", "1000")]
    [InlineData("""time.parse_duration_ns("1.5h")""", "5400000000000")]
    [InlineData("""time.parse_duration_ns("1ns")""", "1")]
    public async Task TimeParseDurationNs(string func, string expected)
    {
        var opts = new WasmPolicyEngineOptions
        {
            SerializationOptions = DefaultJsonOptions,
        };

        opts.ConfigureBuiltins(p => p.DefaultBuiltins = new TimeImports(Output));

        var result = await RunTestCase(func, expected, false, opts);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData("""time.parse_rfc3339_ns("1985-04-12T23:20:50.52Z")""", "482196050520000000")]
    [InlineData("""time.parse_rfc3339_ns("1996-12-19T16:39:57-08:00")""", "851042397000000000")]
    [InlineData("""time.parse_rfc3339_ns("1990-12-31T23:59:59Z")""", "662687999000000000")]
    [InlineData("""time.parse_rfc3339_ns("1937-01-01T12:00:27.87+00:20")""", "-1041337172130000000")]
    [InlineData("""time.parse_rfc3339_ns("2262-04-11T23:47:16.854775807-00:00")""", "9223372036854775807")]
    public async Task TimeParseRfc3339Ns(string func, string expected)
    {
        var opts = new WasmPolicyEngineOptions
        {
            SerializationOptions = DefaultJsonOptions,
        };

        opts.ConfigureBuiltins(p => p.DefaultBuiltins = new TimeImports(Output));

        var result = await RunTestCase(func, expected, false, opts);
        Assert.True(result.Assert);
    }

    private class DebugImports : IOpaCustomBuiltins, IOpaCustomPrinter
    {
        public StringBuilder Output { get; } = new();

        public void Print(IEnumerable<string> args)
        {
            var str = args as string[] ?? args.ToArray();
            Output.AppendJoin(", ", str);
        }

        public void Reset()
        {
        }
    }

    [Theory]
    [InlineData("\"hi\"", "\"hi\"")]
    [InlineData("\"hi\", 1", "\"hi\", 1")]
    [InlineData("""{"a": 1, "b": "aaa"}""", """{"b":"aaa","a":1}""")]
    [InlineData("""[1,2,3]""", """[1,2,3]""")]
    public async Task Print(string args, string expected)
    {
        var src = $$"""
            package sdk

            t1 := o if {
                print({{args}})
                o := true
            }
            """;

        var import = new DebugImports();
        using var eval = await Build(src, "sdk", customBuiltins: p => p.CustomBuiltins.Add(import));

        var result = eval.EvaluateValue(new { t1 = false }, "sdk");

        Assert.True(result.t1);
        Assert.Equal(expected, import.Output.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Trace(bool customPrinter)
    {
        var src = """
            package sdk

            t1 if trace("hi")
            """;

        var import = new DebugImports();

        using var eval = await Build(
            src,
            "sdk",
            customBuiltins: p =>
            {
                if (customPrinter)
                    p.CustomBuiltins.Add(import);
            }
            );

        var result = eval.EvaluateValue(new { t1 = false }, "sdk");

        Assert.True(result.t1);
        Assert.Equal(customPrinter ? "hi" : string.Empty, import.Output.ToString());
    }

    [Fact]
    public async Task UuidRfc4122()
    {
        var src = """
            package sdk
            t1 := uuid.rfc4122("k1")
            t2 := uuid.rfc4122("k2")
            t3 := uuid.rfc4122("k1")
            """;
        using var eval = await Build(src, "sdk");

        var result = eval.EvaluateValue(
            new { t1 = Guid.Empty, t2 = Guid.Empty, t3 = Guid.Empty },
            "sdk"
            );

        Assert.NotNull(result);
        Assert.NotEqual(Guid.Empty, result.t1);
        Assert.NotEqual(Guid.Empty, result.t2);
        Assert.NotEqual(Guid.Empty, result.t3);

        Assert.Equal(result.t1, result.t3);
        Assert.NotEqual(result.t1, result.t2);
    }

    [Theory]
    [InlineData("""uuid.parse("f47ac10b-58cc-4372-c567-0e02b2c3d479")""", """{"variant":"Microsoft","version":4}""")]
    [InlineData("""uuid.parse("f47ac10b-58cc-4372-b567-0e02b2c3d479")""", """{"variant":"RFC4122","version":4}""")]
    [InlineData("""uuid.parse("f47ac10b-58cc-4372-e567-0e02b2c3d479")""", """{"variant":"Future","version":4}""")]
    [InlineData("""uuid.parse("f47ac10b-58cc-7372-8567-0e02b2c3d479")""", """{"variant":"RFC4122","version":7}""")]
    [InlineData("""uuid.parse("f47ac10b-58cc-b372-8567-0e02b2c3d479")""", """{"variant":"RFC4122","version":11}""")]
    [InlineData("""uuid.parse("urn:uuid:f47ac10b-58cc-b372-8567-0e02b2c3d479")""", """{"variant":"RFC4122","version":11}""")]

    // Expected values below are uuid.parse results from OPA v1.22.0.
    [InlineData(
        """uuid.parse("000003e8-48b9-21ee-b200-325096b39f47")""",
        """
        {"clocksequence": 12800, "domain": "Person", "id": 1000, "macvariables": "local:unicast",
        "nodeid": "32-50-96-b3-9f-47", "time": 1693566990121469600, "variant": "RFC4122", "version": 2}
        """
        )]
    [InlineData(
        """uuid.parse("6ba7b810-9dad-11d1-80b4-00c04fd430c8")""",
        """
        {"clocksequence": 180, "macvariables": "global:unicast", "nodeid": "00-c0-4f-d4-30-c8",
        "time": 886630433151182400, "variant": "RFC4122", "version": 1}
        """
        )]
    [InlineData(
        """uuid.parse("URN:UUID:6ba7b810-9dad-11d1-80b4-00c04fd430c8")""",
        """
        {"clocksequence": 180, "macvariables": "global:unicast", "nodeid": "00-c0-4f-d4-30-c8",
        "time": 886630433151182400, "variant": "RFC4122", "version": 1}
        """
        )]
    [InlineData(
        """uuid.parse("000001f4-48b9-21ee-b201-335096b39f47")""",
        """
        {"clocksequence": 12801, "domain": "Group", "id": 500, "macvariables": "local:multicast",
        "nodeid": "33-50-96-b3-9f-47", "time": 1693566990121419600, "variant": "RFC4122", "version": 2}
        """
        )]
    [InlineData(
        """uuid.parse("00000000-0000-2000-8002-010000000000")""",
        """
        {"clocksequence": 2, "domain": "Org", "id": 0, "macvariables": "global:multicast",
        "nodeid": "01-00-00-00-00-00", "time": 6227451273709551616, "variant": "RFC4122", "version": 2}
        """
        )]
    [InlineData(
        """uuid.parse("00000000-0000-2000-8007-030000000000")""",
        """
        {"clocksequence": 7, "domain": "Domain7", "id": 0, "macvariables": "local:multicast",
        "nodeid": "03-00-00-00-00-00", "time": 6227451273709551616, "variant": "RFC4122", "version": 2}
        """
        )]
    [InlineData("""uuid.parse("00000000-0000-4000-c000-000000000000")""", """{"variant":"Microsoft","version":4}""")]
    [InlineData("""uuid.parse("00000000-0000-4000-e000-000000000000")""", """{"variant":"Future","version":4}""")]
    [InlineData("""uuid.parse("00000000-0000-4000-0000-000000000000")""", """{"variant":"Reserved","version":4}""")]
    public async Task UuidParse(string func, string expected, bool fails = false)
    {
        var result = await RunTestCase(func, expected, fails);
        Assert.True(result.Assert);
    }

    [Fact]
    public async Task RandIntN()
    {
        var src = """
            package sdk
            t1 := rand.intn("k1", 1000)
            t2 := rand.intn("k2", 1000)
            t3 := rand.intn("k1", 1000)
            """;
        using var eval = await Build(src, "sdk");

        var result = eval.EvaluateValue(
            new { t1 = -1, t2 = -1, t3 = -1 },
            "sdk"
            );

        Assert.NotNull(result);
        Assert.NotEqual(-1, result.t1);
        Assert.NotEqual(-1, result.t2);
        Assert.NotEqual(-1, result.t3);

        Assert.Equal(result.t1, result.t3);
    }

    // Sets are arrays in JSON, but these built-ins don't accept sets. Input index hides the type from the compiler.
    [Theory]
    [InlineData("""time.date([{1709554547000000000, "UTC"}, 0][input.v])""")]
    [InlineData("""time.clock([{1709554547000000000, "UTC"}, 0][input.v])""")]
    [InlineData("""time.weekday([{1709554547000000000, "UTC"}, 0][input.v])""")]
    [InlineData("""time.format([{1709554547000000000, "UTC"}, 0][input.v])""")]
    [InlineData("""time.diff([{1709554547000000000, "UTC"}, 0][input.v], 1672575347000000000)""")]
    [InlineData("""time.diff(1672575347000000000, [{1709554547000000000, "UTC"}, 0][input.v])""")]
    [InlineData("""strings.split_n("a.b", ".", [{1}, 0][input.v])""")]
    public async Task SetIsNotArrayAsync(string expression)
    {
        var ex = await Assert.ThrowsAsync<OpaBuiltinException>(() => EvaluateInputAsync(expression, "0"));
        Assert.Contains("but got", ex.Message, StringComparison.Ordinal);

        // The same call with a number is valid.
        Assert.NotNull(await EvaluateInputAsync(expression, "1"));
    }

    [Theory]
    [InlineData(
        """
        net.cidr_contains_matches(["127.0.0.64/24", "10.0.0.64/24"], ["127.0.0.64/26", "127.0.0.1", "10.0.0.100", "1.0.0.1"])
        """,
        "{[0, 0], [0, 1], [1, 2]}"
        )]
    [InlineData("""net.cidr_contains_matches("1.1.1.0/24", "1.1.1.128")""", """{["1.1.1.0/24", "1.1.1.128"]}""")]
    [InlineData("""net.cidr_contains_matches(["1.1.1.0/24", "1.1.2.0/24"], "1.1.1.128")""", """{[0, "1.1.1.128"]}""")]
    [InlineData(
        """
        net.cidr_contains_matches([["1.1.0.0/16", "foo"], "1.1.2.0/24"], ["1.1.1.128", ["1.1.254.254", "bar"]])
        """,
        """{[0, 0], [0, 1]}"""
        )]
    [InlineData(
        """
        net.cidr_contains_matches([["1.1.0.0/16", "foo", 1], "1.1.2.0/24"], {"x": "1.1.1.128", "y": ["1.1.254.254", "bar"]})
        """,
        """{[0, "x"], [0, "y"]}"""
        )]
    [InlineData(
        """
        net.cidr_contains_matches([["1.1.2.0/24", "foo", 1], "1.1.0.0/16"], {"x": "1.1.1.128", "y": ["1.1.254.254", "bar"]})
        """,
        """{[1, "x"], [1, "y"]}"""
        )]
    [InlineData(
        """
        net.cidr_contains_matches({["1.1.0.0/16", "foo", 1], "1.1.2.0/24"}, {"x": "1.1.1.128", "y": ["1.1.254.254", "bar"]})
        """,
        """{[["1.1.0.0/16", "foo", 1], "x"], [["1.1.0.0/16", "foo", 1], "y"]}"""
        )]
    [InlineData(
        """
        net.cidr_contains_matches({["1.1.2.0/24", "foo", 1], "1.1.0.0/16"}, {"x": "1.1.1.128", "y": ["1.1.254.254", "bar"]})
        """,
        """{["1.1.0.0/16", "x"], ["1.1.0.0/16", "y"]}"""
        )]
    public async Task NetCidrContainsMatchesObjects(string func, string expected)
    {
        var result = await RunTestCase(func, expected);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData(
        """net.cidr_contains_matches({["10.0.0.0/8", {"a"}]}, {"x": "10.0.0.1"})""",
        """{[["10.0.0.0/8", {"a"}], "x"]}"""
        )]
    [InlineData("""net.cidr_contains_matches(["10.0.0.0/25"], "10.0.0.1")""", """{[0, "10.0.0.1"]}""")]
    [InlineData("""net.cidr_contains_matches(["10.0.0.5/32"], "10.0.0.5")""", """{[0, "10.0.0.5"]}""")]
    [InlineData("""net.cidr_contains_matches(["10.0.0.5/32"], ["10.0.0.5"])""", "{[0, 0]}")]
    [InlineData("""net.cidr_contains_matches(["10.0.0.128/25"], "10.0.0.200")""", """{[0, "10.0.0.200"]}""")]
    [InlineData("""net.cidr_contains_matches(["10.0.0.128/25"], "10.0.0.100")""", "set()")]
    [InlineData("""net.cidr_contains_matches(["10.0.0.5/32"], "10.0.0.6")""", "set()")]
    [InlineData("""net.cidr_contains_matches(["10.0.0.0/24"], "10.0.0.1")""", """{[0, "10.0.0.1"]}""")]
    [InlineData("""net.cidr_contains_matches(["10.0.0.5/32"], "10.0.0.5/32")""", """{[0, "10.0.0.5/32"]}""")]
    [InlineData("""net.cidr_contains_matches(["2001:db8::/25"], "2001:db8::1")""", """{[0, "2001:db8::1"]}""")]
    [InlineData("""net.cidr_contains_matches(["2001:db8::5/128"], "2001:db8::5")""", """{[0, "2001:db8::5"]}""")]
    [InlineData("""net.cidr_contains_matches(["2001:db8::5/128"], "2001:db8::6")""", "set()")]
    [InlineData("""net.cidr_contains_matches(["2001:db8::/24"], "2001:db8::1")""", """{[0, "2001:db8::1"]}""")]
    public async Task NetCidrContainsMatchesHost(string func, string expected)
    {
        var result = await RunTestCase(func, expected);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData("""net.cidr_merge(["192.0.128.0/24", "192.0.129.0/24"])""", """{"192.0.128.0/23"}""")]
    [InlineData("net.cidr_is_valid(\"192.168.0.0/30\")", "true")]
    [InlineData("net.cidr_is_valid(\"192.168.0.500/30\")", "false")]
    [InlineData("""net.cidr_expand("192.168.0.0/30")""", """{"192.168.0.0", "192.168.0.1", "192.168.0.2", "192.168.0.3"}""")]
    public async Task Net(string func, string expected)
    {
        var result = await RunTestCase(func, expected);
        Assert.True(result.Assert);
    }

    [Fact]
    public async Task NetCidrExpandBareIpFails()
    {
        var result = await RunTestCase("""net.cidr_expand("10.0.0.1")""", "set()", fails: true);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData("""net.cidr_merge(["192.0.128.0/24", "192.0.129.0/24"])""", """{"192.0.128.0/23"}""")]
    [InlineData("""net.cidr_merge(["2001:0db8::/32", "2001:0db9::/32"])""", """{"2001:db8::/31"}""")]

    // Expected values below are net.cidr_merge results from OPA v1.19.0.
    [InlineData("""net.cidr_merge(["10.0.0.1"])""", """{"10.0.0.1/8"}""")]
    [InlineData("""net.cidr_merge(["172.16.0.1"])""", """{"172.16.0.1/16"}""")]
    [InlineData("""net.cidr_merge(["192.168.1.1"])""", """{"192.168.1.1/24"}""")]
    [InlineData("""net.cidr_merge(["224.0.0.1"])""", """{"224.0.0.1/24"}""")]
    [InlineData("""net.cidr_merge(["10.0.0.1", "192.168.1.1"])""", """{"10.0.0.1/8", "192.168.1.1/24"}""")]
    [InlineData("""net.cidr_merge(["10.0.0.1", "10.0.0.2"])""", """{"10.0.0.0/8"}""")]
    [InlineData("""net.cidr_merge(["10.0.0.1", "10.0.0.1"])""", """{"10.0.0.0/8"}""")]
    [InlineData("""net.cidr_merge(["10.0.0.1", "11.0.0.1"])""", """{"10.0.0.0/7"}""")]
    [InlineData("""net.cidr_merge(["10.0.0.1", "10.1.0.0/16"])""", """{"10.0.0.0/8"}""")]
    [InlineData("""net.cidr_merge(["11.0.0.1", "12.0.0.0/8"])""", """{"11.0.0.0/8", "12.0.0.0/8"}""")]
    [InlineData("""net.cidr_merge(["10.0.0.1", "12.0.0.0/8"])""", """{"10.0.0.1/8", "12.0.0.0/8"}""")]
    [InlineData("""net.cidr_merge(["192.168.1.1", "192.168.0.5"])""", """{"192.168.0.0/23"}""")]
    [InlineData("""net.cidr_merge(["192.168.1.1", "192.168.3.0/24"])""", """{"192.168.1.1/24", "192.168.3.0/24"}""")]
    [InlineData("""net.cidr_merge(["10.0.0.5/24"])""", """{"10.0.0.0/24"}""")]
    public async Task NetCidrMerge(string func, string expected)
    {
        var result = await RunTestCase(func, expected);
        Assert.True(result.Assert);
    }

    [Fact]
    public async Task NetLookupIP()
    {
        var src = """
            package sdk
            t1 := net.lookup_ip_addr("google.com")
            t2 := net.lookup_ip_addr("bing.com1")
            """;
        using var eval = await Build(src, "sdk");

        var result = eval.EvaluateValue(
            new
            {
                t1 = Array.Empty<string>(),
                t2 = Array.Empty<string>(),
            },
            "sdk"
            );

        // Assert.Collection(
        //     result.t1,
        //     p => Assert.Equal("142.251.215.238", p),
        //     p => Assert.Equal("2607:f8b0:400a:80b::200e", p)
        //     );

        Assert.NotNull(result.t1);
        Assert.Null(result.t2);
    }

    [Theory]
    [InlineData("""base64url.encode_no_pad("message")""", "\"bWVzc2FnZQ\"")]
    [InlineData("""hex.decode("6d657373616765")""", "\"message\"")]
    [InlineData("""hex.encode("message")""", "\"6d657373616765\"")]
    [InlineData("""urlquery.encode("x=https://w.org/ref/#encoding")""", "\"x%3Dhttps%3A%2F%2Fw.org%2Fref%2F%23encoding\"")]
    [InlineData("""urlquery.decode("x%3Dhttps%3A%2F%2Fw.org%2Fref%2F%23encoding")""", "\"x=https://w.org/ref/#encoding\"")]
    [InlineData(
        """urlquery.decode_object("e=1&e=2&d=b&d=a&c=true&b=bbb&a=1")""",
        """{"a": ["1"], "b": ["bbb"], "c": ["true"], "d": ["b", "a"], "e": ["1", "2"]}"""
        )]
    [InlineData(
        """urlquery.encode_object({"a": "1", "b": "bbb", "c": "true", "d": {"a", "b"}, "e": ["1", "2"]})""",
        "\"e=1&e=2&d=b&d=a&c=true&b=bbb&a=1\""
        )]
    [InlineData("""urlquery.encode_object({})""", "\"\"")]
    [InlineData("""urlquery.encode_object({"a": "b?b"})""", "\"a=b%3Fb\"")]
    public async Task Encoding(string func, string expected)
    {
        var result = await RunTestCase(func, expected);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData("""regex.find_n("aa", "aaabbbaaaccc", 1)""", "[\"aa\"]")]
    [InlineData("""regex.find_n("aa", "aaabbbaaaccc", -1)""", "[\"aa\", \"aa\"]")]
    [InlineData("""regex.find_n("aa", "aaabbbaaaccc", 0)""", "[]")]
    [InlineData("""regex.find_n("aa", "aaabbbaaaccc", 5)""", "[\"aa\", \"aa\"]")]
    [InlineData("""regex.replace("aaabbbaaccca", "a+", "x")""", "\"xbbbxcccx\"")]
    [InlineData("""regex.split("a+", "aaabbbaaccca")""", "[\"\", \"bbb\", \"ccc\", \"\"]")]
    public async Task Regex(string func, string expected)
    {
        var result = await RunTestCase(func, expected);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData("""regex.template_match("urn:foo:{.*}", "urn:foo:bar:baz", "{", "}")""", "true")]
    [InlineData("""regex.template_match("urn:foo.bar.com:{.*}", "urn:foo.bar.com:bar:baz", "{", "}")""", "true")]
    [InlineData("""regex.template_match("urn:foo.bar.com:{.*}", "urn:foo.com:bar:baz", "{", "}")""", "false")]
    [InlineData("""regex.template_match("urn:foo.bar.com:{.*}", "foobar", "{", "}")""", "false")]
    [InlineData("""regex.template_match("urn:foo.bar.com:{.{1,2}}", "urn:foo.bar.com:aa", "{", "}")""", "true")]
    [InlineData("""regex.template_match("urn:foo.bar.com:{.*{}", "", "{", "}")""", "true", true)]
    [InlineData("""regex.template_match("urn:foo:<.*>", "urn:foo:bar:baz", "<", ">")""", "true")]
    public async Task RegexTemplateMatch(string func, string expected, bool fails = false)
    {
        var result = await RunTestCase(func, expected, fails);
        Assert.True(result.Assert);
    }

    [Fact]
    public async Task OpaRuntime()
    {
        var src = """
            package sdk
            r := opa.runtime()
            """;
        using var eval = await Build(src, "sdk");

        var result = eval.EvaluateValue(
            new { r = new JsonObject(), },
            "sdk"
            );

        Assert.NotNull(result.r);
        Output.WriteLine(result.r.ToString());
    }

    [Theory]
    [InlineData("""semver.is_valid("1.1.12-rc1+foo")""", "true")]
    [InlineData("""semver.is_valid("1.1.12-rc.1+foo")""", "true")]
    [InlineData("""semver.is_valid("v1.1.12-rc1+foo")""", "false")]
    [InlineData("""semver.is_valid(1)""", "false")]
    [InlineData("""semver.is_valid(["1.1.12-rc1+foo"])""", "false")]
    [InlineData("""semver.compare("1.1.12-rc1+foo", "1.1.12-rc1+foo")""", "0")]
    [InlineData("""semver.compare("1.1.12", "foo")""", "0", true)]
    [InlineData("""semver.compare("foo", "1.1.12")""", "0", true)]
    [InlineData("""semver.compare("1.2.12", "1.1.12")""", "1")]
    [InlineData("""semver.compare("1.1.12", "1.2.12")""", "-1")]
    public async Task Semver(string func, string expected, bool fails = false)
    {
        var result = await RunTestCase(func, expected, fails);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData("""json.verify_schema({})""", "[true,null]")]
    [InlineData("""json.verify_schema("{}")""", "[true,null]")]
    [InlineData("""json.verify_schema({"a": {"foo": 1}})""", "[true,null]")]
    [InlineData("""json.verify_schema({"properties": { "id": { "type": "UNKNOWN" } }, "required": ["id"] })""", """[false,"'UNKNOWN' is not a valid JSON Schema value type"]""")]
    public async Task JsonVerifySchema(string func, string expected)
    {
        var result = await RunTestCase(func, expected);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData("""json.match_schema({}, {})""", "[true,[]]")]
    [InlineData("""json.match_schema({}, `{"a":"`)""", "[false,[]]", true)]
    [InlineData("""json.match_schema(`{"a":"`, {})""", "[false,[]]", true)]
    [InlineData("""json.match_schema({"id":5}, {"properties":{"id":{"type":"integer"}},"required":["id"]})""", "[true,[]]")]
    [InlineData("""json.match_schema(`{"id":5}`, {"properties":{"id":{"type":"integer"}},"required":["id"]})""", "[true,[]]")]
    [InlineData("""json.match_schema({"id":"test"}, {"properties":{"id":{"type":"integer"}},"required":["id"]})[0]""", "false")]
    public async Task JsonMatchSchema(string func, string expected, bool fails = false)
    {
        var result = await RunTestCase(func, expected, fails);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData("""object.subset({"a": "b", "c": {"x": {10, 15, 20, 25}, "y": "z"}}, {"c": {"x": {10, 15, 20}}})""", "true")]
    [InlineData("""object.subset({"a": "b", "c": {"x": [10, 15, 20, 25]}, "y": "z"}, {"c": {"x": [10, 15, 20]}})""", "true")]
    [InlineData("""object.subset({"a": "b", "c": {"x": {10, 15, 20, 25}}, "y": "z"}, {"c": {"x": {10, 15, 20, 35}}})""", "false")]
    [InlineData("""object.subset({10, 15, 20, 25}, {25, 15, 10})""", "true")]
    [InlineData("""object.subset([10, 15, 20, 25], [10, 15])""", "true")]
    [InlineData("""object.subset([10, 15, 20, 25], {15, 10})""", "true")]
    [InlineData("""object.subset([{"a": 1}, {"b": "a"}], [{"b": "a"}])""", "true")]
    [InlineData("""object.subset([{"a": 1}, {"b": "a"}], {{"b": "a"}})""", "true")]
    [InlineData("""object.subset([1, 2, 1, 2, 3], [2, 3])""", "true")]
    [InlineData("""object.subset([1, 2, 1, 2, 3], [2, 3, 1])""", "false")]
    [InlineData("""object.subset({10, 15, 20, 25}, [15, 10])""", "false", true)]
    [InlineData("""object.subset({1: "a", 2: "b"}, {2: "b"})""", "true")]
    [InlineData("""object.subset({1: "a", 2: "b"}, {2: "a"})""", "false")]
    [InlineData("""object.subset({1: "a", "1": "b"}, {1: "a"})""", "true")]
    [InlineData("""object.subset({1: "a"}, {"1": "a"})""", "false")]
    [InlineData("""object.subset({"a": [1, 2]}, {"a": {1}})""", "false")]
    [InlineData("""object.subset([[{"__rego_set": [1]}]], {[{"__rego_set": [1]}]})""", "true")]
    [InlineData("""object.subset([{"__rego_set": [1, 2]}], [{"__rego_set": [1]}])""", "false")]
    [InlineData("object.subset([1, 2], [])", "true")]
    [InlineData("object.subset([1, 1], {1, 2})", "false")]
    public async Task ObjectSubset(string func, string expected, bool fails = false)
    {
        var result = await RunTestCase(func, expected, fails);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData("""units.parse_bytes("1.2")""", "1")]
    [InlineData("""units.parse_bytes("10")""", "10")]
    [InlineData("""units.parse_bytes("10.0")""", "10")]
    [InlineData("""units.parse_bytes("10K")""", "10000")]
    [InlineData("""units.parse_bytes("10KB")""", "10000")]
    [InlineData("""units.parse_bytes("10KI")""", "10240")]
    [InlineData("""units.parse_bytes("10KIB")""", "10240")]
    [InlineData("""units.parse_bytes("10M")""", "10000000")]
    [InlineData("""units.parse_bytes("10MI")""", "10485760")]
    [InlineData("""units.parse_bytes("10G")""", "10000000000")]
    [InlineData("""units.parse_bytes("10GI")""", "10737418240")]
    [InlineData("""units.parse_bytes("10T")""", "10000000000000")]
    [InlineData("""units.parse_bytes("10TB")""", "10000000000000")]
    [InlineData("""units.parse_bytes("10TI")""", "10995116277760")]
    [InlineData("""units.parse_bytes("10TIB")""", "10995116277760")]
    [InlineData("""units.parse_bytes("10P")""", "10000000000000000")]
    [InlineData("""units.parse_bytes("10PI")""", "11258999068426240")]
    [InlineData("""units.parse_bytes("10PIB")""", "11258999068426240")]
    [InlineData("""units.parse_bytes("10E")""", "10000000000000000000")]

    // Native implementation seems does rounding (result will be 11529215046068470000).
    [InlineData("""units.parse_bytes("10EI")""", "11529215046068469760")]
    [InlineData("""units.parse_bytes("10EIB")""", "11529215046068469760")]
    [InlineData("""units.parse_bytes("b")""", "0", true)]
    [InlineData("""units.parse_bytes(`1.2"ki"`)""", "1228")]
    [InlineData("""units.parse_bytes(`-1b`)""", "0", true)]
    public async Task UnitsParseBytes(string func, string expected, bool fails = false)
    {
        Output.WriteLine("Ordinal");
        var result = await RunTestCase(func, expected, fails);
        Assert.True(result.Assert);

        Output.WriteLine("Lower case");
        var lowerCase = await RunTestCase(func.ToLowerInvariant(), expected, fails);
        Assert.True(lowerCase.Assert);
    }

    [Theory]
    [InlineData("""units.parse("1.2m")""", "0.0012")]
    [InlineData("""units.parse("1.2")""", "1.2")]
    [InlineData("""units.parse("10")""", "10")]
    [InlineData("""units.parse("10.0")""", "10")]
    [InlineData("""units.parse("10.0k")""", "10000")]
    [InlineData("""units.parse("10K")""", "10000")]
    [InlineData("""units.parse("10KI")""", "10240")]
    [InlineData("""units.parse("10M")""", "10000000")]
    [InlineData("""units.parse("10MI")""", "10485760")]
    [InlineData("""units.parse("10G")""", "10000000000")]
    [InlineData("""units.parse("10GI")""", "10737418240")]
    [InlineData("""units.parse("10T")""", "10000000000000")]
    [InlineData("""units.parse("10TI")""", "10995116277760")]
    [InlineData("""units.parse("10P")""", "10000000000000000")]
    [InlineData("""units.parse("10PI")""", "11258999068426240")]
    [InlineData("""units.parse("10E")""", "10000000000000000000")]

    // Native implementation seems does rounding (result will be 11529215046068470000).
    [InlineData("""units.parse("10EI")""", "11529215046068469760")]
    [InlineData("""units.parse("b")""", "0", true)]
    [InlineData("""units.parse(`1.2"ki"`)""", "1228.8")]
    [InlineData("""units.parse(`-1b`)""", "0", true)]
    public async Task UnitsParse(string func, string expected, bool fails = false)
    {
        var result = await RunTestCase(func, expected, fails);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ErrorHandling(bool strictErrors)
    {
        var src = """
            package sdk

            import rego.v1

            allow if {
                io.jwt.verify_hs256("xxxxx", "secret")
                [_, payload, _] := io.jwt.decode("xxxxx")
                payload.role == "admin"
            }

            reason contains "invalid JWT supplied as input" if {
                not io.jwt.decode("xxxxx")
            }
            """;

        var opts = new WasmPolicyEngineOptions
        {
            StrictBuiltinErrors = strictErrors,
        };

        opts.ConfigureBuiltins(p => p.DefaultBuiltins = new DefaultOpaImportsAbi());

        using var eval = await Build(src, "sdk", opts);

        if (strictErrors)
            Assert.Throws<OpaBuiltinException>(() => eval.EvaluateRaw(null, "sdk"));
        else
        {
            var result = eval.EvaluateRaw(null, "sdk");
            var expected = """[{"result":{"reason":["invalid JWT supplied as input"]}}]""";
            Assert.Equal(expected, result);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ErrorHandlingRaw(bool strictErrors)
    {
        var src = """
            package sdk
            import rego.v1
            r := units.parse_bytes("xx")
            """;

        var opts = new WasmPolicyEngineOptions { StrictBuiltinErrors = strictErrors };
        opts.ConfigureBuiltins(p => p.DefaultBuiltins = new DefaultOpaImportsAbi());

        using var eval = await Build(src, "sdk/r", opts);

        if (strictErrors)
            Assert.Throws<OpaBuiltinException>(() => eval.EvaluateRaw(null, "sdk/r"));
        else
        {
            var result = eval.EvaluateRaw(null, "sdk/r");
            var expected = """[]""";
            Assert.Equal(expected, result);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ErrorHandlingObjectNullable(bool strictErrors)
    {
        var src = """
            package sdk
            import rego.v1
            r := units.parse_bytes("xx")
            """;

        var opts = new WasmPolicyEngineOptions { StrictBuiltinErrors = strictErrors };
        opts.ConfigureBuiltins(p => p.DefaultBuiltins = new DefaultOpaImportsAbi());

        using var eval = await Build(src, "sdk/r", opts);

        if (strictErrors)
            Assert.Throws<OpaBuiltinException>(() => eval.EvaluateOrDefault<object?, ulong?>(null, "sdk/r"));
        else
        {
            var result = eval.EvaluateOrDefault<object?, ulong?>(null, "sdk/r");
            Assert.Null(result.Result);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ErrorHandlingObject(bool strictErrors)
    {
        var src = """
            package sdk
            import rego.v1
            r := units.parse_bytes("xx")
            """;

        var opts = new WasmPolicyEngineOptions { StrictBuiltinErrors = strictErrors };
        opts.ConfigureBuiltins(p => p.DefaultBuiltins = new DefaultOpaImportsAbi());

        using var eval = await Build(src, "sdk/r", opts);

        if (strictErrors)
            Assert.Throws<OpaBuiltinException>(() => eval.Evaluate<object?, ulong>(null, "sdk/r"));
        else
            Assert.Throws<OpaEvaluationException>(() => eval.Evaluate<object?, ulong>(null, "sdk/r"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ErrorHandlingPredicate(bool strictErrors)
    {
        var src = """
            package sdk
            import rego.v1
            r := true if { units.parse_bytes("xx") == 1 }
            """;

        var opts = new WasmPolicyEngineOptions { StrictBuiltinErrors = strictErrors };
        opts.ConfigureBuiltins(p => p.DefaultBuiltins = new DefaultOpaImportsAbi());

        using var eval = await Build(src, "sdk/r", opts);

        if (strictErrors)
            Assert.Throws<OpaBuiltinException>(() => eval.EvaluatePredicate<object?>(null, "sdk/r"));
        else
        {
            var result = eval.EvaluatePredicate<object?>(null, "sdk/r");
            Assert.False(result.Result);
        }
    }

    [Theory]
    [InlineData("""numbers.range_step(1, 3, 1)""", "[1,2,3]")]
    [InlineData("""numbers.range_step(3, 1, 1)""", "[3,2,1]")]
    [InlineData("""numbers.range_step(1, 6, 2)""", "[1,3,5]")]
    [InlineData("""numbers.range_step(1, 1, 2)""", "[1]")]
    [InlineData("""numbers.range_step(1, 1, -2)""", "[]", true)]
    public async Task NumbersRangeStep(string func, string expected, bool fails = false)
    {
        var result = await RunTestCase(func, expected, fails);
        Assert.True(result.Assert);
    }

    [Theory]
    [InlineData("""glob.quote_meta(`[foo*]`)""", @"`\[foo\*\]`")]
    [InlineData("""glob.quote_meta(`{foo*}`)""", @"`\{foo\*\}`")]
    [InlineData("""glob.quote_meta(`*?\[]{}`)""", @"`\*\?\\\[\]\{\}`")]
    [InlineData("""glob.quote_meta(`some text and *?\[]{}`)""", @"`some text and \*\?\\\[\]\{\}`")]
    public async Task GlobQuoteMeta(string func, string expected, bool fails = false)
    {
        var result = await RunTestCase(func, expected, fails);
        Assert.True(result.Assert);
    }

    private const string GraphSimple = """
        {
            "root": [ "lvl1" ],
            "lvl1": [ "lvl2", "lvl3" ],
            "lvl2": [ "lvl4" ],
            "lvl3": [],
            "lvl4": [],
        }
        """;

    private const string GraphNoEdge = """
        {
            "root": [ "lvl1" ],
            "lvl1": [ "lvl2", "lvl3" ],
            "lvl2": [ "lvl4", "na" ],
            "lvl3": [],
            "lvl4": [],
        }
        """;

    private const string GraphMixed = """
        {
            "root": { "lvl1" },
            "lvl1": { "lvl2", "lvl3" },
            "lvl2": [ "lvl4" ],
            "lvl3": [],
            "lvl4": [],
        }
        """;

    [Theory]
    [InlineData(
        $"graph.reachable_paths({GraphSimple}, {{ \"root\" }})",
        """{ [ "root", "lvl1", "lvl2", "lvl4" ], [ "root", "lvl1", "lvl3" ] }"""
        )]
    [InlineData(
        $"graph.reachable_paths({GraphMixed}, {{ \"root\" }})",
        """{ [ "root", "lvl1", "lvl2", "lvl4" ], [ "root", "lvl1", "lvl3" ] }"""
        )]
    [InlineData(
        $"graph.reachable_paths({GraphNoEdge}, {{ \"root\" }})",
        """{ [ "root", "lvl1", "lvl2", "lvl4" ], [ "root", "lvl1", "lvl3" ], [ "root", "lvl1", "lvl2" ] }"""
        )]
    public async Task GraphReachablePaths(string func, string expected)
    {
        var result = await RunTestCase(func, expected);
        Assert.True(result.Assert);
    }

    // Expected values are from OPA v1.22.2.
    [Theory]
    [InlineData("""x\\y""", """x\\y""")]
    [InlineData("""a\\""", """a\\""")]
    [InlineData("\\\"q\\\"", "\\\"q\\\"")]
    [InlineData("\\\"", "\\\"")]
    [InlineData("""a\nb\tc""", """a\nb\tc""")]
    [InlineData("""\u0001\u2028""", """\u0001\u2028""")]
    [InlineData("é😀<&>", "é😀<&>")]
    [InlineData("{0}", "{0}")]
    [InlineData("", "")]
    public async Task SprintfStringAsync(string value, string expected)
    {
        var actual = await EvaluateInputAsync("[sprintf(\"%s\", [input.v]), sprintf(\"%v\", [input.v])]", $"\"{value}\"");

        AssertJson($"""["{expected}", "{expected}"]""", actual);
    }

    // Expected values are from OPA v1.22.2.
    [Theory]
    [InlineData("input.v", "null", "null")]
    [InlineData("input.v", "[]", "[]")]
    [InlineData("input.v", "{}", "{}")]
    [InlineData("input.v", """[[1, ["a\\"]], null, true, 1.5, ""]""", """[[1, ["a\\"]], null, true, 1.5, ""]""")]
    [InlineData("input.v", """{"k\"": ["v"], "a": {"z": null, "b": []}}""", """{"a": {"b": [], "z": null}, "k\"": ["v"]}""")]
    [InlineData("input.v", """["é😀<&>", "\n\u0007\u0001\u007f\u2028\u00a0"]""", """["é😀<&>", "\n\a\x01\x7f\u2028\u00a0"]""")]
    [InlineData("input.v", "[\"\U000e0001\"]", """["\U000e0001"]""")]
    [InlineData("{x | some x in input.v}", "[]", "set()")]
    [InlineData("{x | some x in input.v}", "[2, 1, 10, 1.5, -1]", "{-1, 1, 1.5, 2, 10}")]
    [InlineData(
        "{x | some x in input.v}",
        """[{}, [], "b", "a", 1, true, false, null]""",
        """{null, false, true, 1, "a", "b", [], {}}"""
        )]
    [InlineData("{x | some x in input.v}", "[[2], [1, 5], [1]]", "{[1], [1, 5], [2]}")]
    [InlineData(
        "{x | some x in input.v}",
        """[{"b": 1}, {"a": 2}, {"a": 1, "b": 0}, {"a": 1}]""",
        """{{"a": 1}, {"a": 1, "b": 0}, {"a": 2}, {"b": 1}}"""
        )]
    [InlineData("{x | some x in input.v}", """["😀", "\uffee"]""", """{"￮", "😀"}""")]
    [InlineData("{\"a\": {x | some x in input.v}, \"b\": [{1}, set()]}", "[1]", """{"a": {1}, "b": [{1}, set()]}""")]
    public async Task SprintfCollectionAsync(string expression, string value, string expected)
    {
        var actual = await EvaluateInputAsync($"[sprintf(\"%s\", [{expression}]), sprintf(\"%v\", [{expression}])]", value);

        Assert.Equal([expected, expected], actual.AsArray().Select(p => p!.GetValue<string>()));
    }

    [Theory]
    [InlineData("[%s]", "null", "[null]")]
    [InlineData("[%3s]", "\"\"", "[   ]")]
    [InlineData("[%5s]", "\"\\\"q\\\"\"", "[  \"q\"]")]
    public async Task SprintfPaddingAsync(string format, string value, string expected)
    {
        var actual = await EvaluateInputAsync($"sprintf(\"{format}\", [input.v])", value);

        Assert.Equal(expected, actual.GetValue<string>());
    }

    // Expected values are from OPA v1.22.2.
    [Theory]
    [InlineData("%d", "0", "0")]
    [InlineData("%d", "-10", "-10")]
    [InlineData("%d", "2147483648", "2147483648")]
    [InlineData("%d", "-9223372036854775808", "-9223372036854775808")]
    [InlineData("%d", "123456789123456789123", "123456789123456789123")]
    [InlineData("%25d", "-123456789123456789123", "   -123456789123456789123")]
    [InlineData("%b", "0", "0")]
    [InlineData("%b", "-3", "-11")]
    [InlineData("%b", "4294967296", "100000000000000000000000000000000")]
    [InlineData("%o", "-8", "-10")]
    [InlineData("%o", "123456789123456789123", "15305164771541574665203")]
    [InlineData("%x", "0", "0")]
    [InlineData("%x", "-255", "-ff")]
    [InlineData("%.4x", "255", "00ff")]
    [InlineData("%X", "3000000000", "B2D05E00")]
    [InlineData("%x", "18446744073709551615", "ffffffffffffffff")]
    [InlineData("%X", "-123456789123456789123", "-6B14E9F9B0DF36A83")]
    [InlineData("%f", "1e30", "1000000000000000019884624838656.000000")]
    [InlineData("%.2f", "-1.005", "-1.00")]
    [InlineData("%.20f", "0.1", "0.10000000000000000555")]
    [InlineData("%.0f", "2.5", "2")]
    [InlineData("%.0f", "3.5", "4")]
    [InlineData("%.2f", "0.125", "0.12")]
    [InlineData("%.3e", "1e-300", "1.000e-300")]
    [InlineData("%g", "1e100", "1e+100")]
    public async Task SprintfNumberAsync(string format, string value, string expected)
    {
        var actual = await EvaluateInputAsync($"sprintf(\"{format}\", [input.v])", value);

        Assert.Equal(expected, actual.GetValue<string>());
    }

    // Expected values are from OPA v1.22.2.
    [Theory]
    [InlineData("%05d", "42", "00042")]
    [InlineData("%05d", "-42", "-0042")]
    [InlineData("%5d", "-42", "  -42")]
    [InlineData("%08.3f", "-12.34", "-012.340")]
    [InlineData("%8.3f", "12.34", "  12.340")]
    [InlineData("%012f", "1.5", "00001.500000")]
    [InlineData("%12f", "1.5", "    1.500000")]
    [InlineData("%10.3d", "42", "       042")]
    [InlineData("%010.3d", "42", "       042")]
    [InlineData("%010b", "5", "0000000101")]
    [InlineData("%05v", "-7", "-0007")]
    [InlineData("%08x", "255", "000000ff")]
    [InlineData("%05s", "\"é\"", "0000é")]
    [InlineData("%05v", "\"ab\"", "000ab")]
    [InlineData("%8x", "\"é\"", "    c3a9")]
    [InlineData("%.0s", "\"abc\"", "")]
    [InlineData("%.2v", "\"😀😀😀\"", "😀😀")]
    [InlineData("%4s", "\"😀\"", "   😀")]
    [InlineData("%.10s", "\"ab\"", "ab")]
    [InlineData("%.3s", "[\"ab\"]", "[\"a")]
    [InlineData("%x", "[\"ab\"]", "5b226162225d")]
    [InlineData("%X", "null", "6E756C6C")]
    [InlineData("%x", "true", "74727565")]
    [InlineData("%x", "\"\"", "")]
    public async Task SprintfWidthAndPrecisionAsync(string format, string value, string expected)
    {
        var actual = await EvaluateInputAsync($"sprintf(\"{format}\", [input.v])", value);

        Assert.Equal(expected, actual.GetValue<string>());
    }

    // Expected values are from OPA v1.22.2.
    [Theory]
    [InlineData("1h30m", "5400000000000")]
    [InlineData("+1.5h", "5400000000000")]
    [InlineData("-1d", "-86400000000000")]
    [InlineData("1.5d", "129600000000000")]
    [InlineData("1.d", "86400000000000")]
    [InlineData("0.1d", "8640000000000")]
    [InlineData("1y2w3d4h5m6s7ms8us9ns", "33019506007008009")]
    [InlineData("1.123456789s", "1123456789")]
    [InlineData(".5s", "500000000")]
    [InlineData("5.s", "5000000000")]
    [InlineData("-0", "0")]
    [InlineData("1μs", "1000")]
    [InlineData("1.00000000001h", "3600000000036")]
    [InlineData("-9223372036854775808ns", "-9223372036854775808")]
    [InlineData("0.0000001d", "8640000")]
    [InlineData("100000d", "8640000000000000000")]
    public async Task TimeParseDurationNsAsync(string value, string expected)
    {
        var actual = await EvaluateInputAsync("sprintf(\"%v\", [time.parse_duration_ns(input.v)])", JsonSerializer.Serialize(value));

        Assert.Equal(expected, actual.GetValue<string>());
    }

    // Expected values are from OPA v1.22.2.
    [Theory]
    [InlineData(-1L, 0, 0, 0, "-1")]
    [InlineData(-1L, 0, 1, 0, "2678399999999999")]
    [InlineData(-86400000000001L, 0, -1, 0, "-2678400000000001")]
    [InlineData(1672575347123456789L, 1, 2, 3, "1709554547123456789")]
    [InlineData(951782400000000000L, 0, 12, 0, "983404800000000000")]
    [InlineData(951782400000000000L, 0, -1, -1, "949017600000000000")]
    [InlineData(0L, -100, 1200, 0, "0")]
    [InlineData(0L, 0, -25, 0, "-65836800000000000")]
    [InlineData(0L, 10000, -120000, 31, "2678400000000000")]
    [InlineData(0L, 0, 0, -106751, "-9223286400000000000")]
    [InlineData(1709164800000000001L, -4, 48, 366, "1740787200000000001")]
    public async Task TimeAddDateAsync(long ns, int years, int months, int days, string expected)
    {
        var actual = await EvaluateInputAsync(
            "sprintf(\"%v\", [time.add_date(input.v[0], input.v[1], input.v[2], input.v[3])])",
            $"[{ns}, {years}, {months}, {days}]"
            );

        Assert.Equal(expected, actual.GetValue<string>());
    }

    // Expected values are from OPA v1.22.2.
    [Theory]
    [InlineData("2024-01-01T00:00:00.12345678Z", "1704067200123456780")]
    [InlineData("2024-01-01T00:00:00.1234567891Z", "1704067200123456789")]
    [InlineData("2024-01-01T00:00:00.000000010+02:00", "1704060000000000010")]
    [InlineData("1969-12-31T23:59:59.999999999Z", "-1")]
    public async Task TimeParseRfc3339NsFractionAsync(string value, string expected)
    {
        var actual = await EvaluateInputAsync("sprintf(\"%v\", [time.parse_rfc3339_ns(input.v)])", JsonSerializer.Serialize(value));

        Assert.Equal(expected, actual.GetValue<string>());
    }

    // Expected values are from OPA v1.22.2.
    [Theory]
    [InlineData("2006-01-02 15:04 Z07:00", "2024-01-01 10:20 Z", "1704104400000000000")]
    [InlineData("2006-01-02 15:04 Z07:00", "2024-01-01 10:20 +02:00", "1704097200000000000")]
    [InlineData("2006-01-02 15:04 Z0700", "2024-01-01 10:20 Z", "1704104400000000000")]
    [InlineData("2006-01-02T15:04:05.000000000Z07:00", "2024-01-01T00:00:00.000000001Z", "1704067200000000001")]
    public async Task TimeParseNsLayoutAsync(string layout, string value, string expected)
    {
        var actual = await EvaluateInputAsync(
            "sprintf(\"%v\", [time.parse_ns(input.v[0], input.v[1])])",
            JsonSerializer.Serialize(new[] { layout, value })
            );

        Assert.Equal(expected, actual.GetValue<string>());
    }

    // Expected values are from OPA v1.22.2.
    [Theory]
    [InlineData("1.2m", "0.0012")]
    [InlineData("-5", "-5")]
    [InlineData("+5", "5")]
    [InlineData(".5", "0.5")]
    [InlineData("5.", "5")]
    [InlineData("1e3k", "1000000")]
    [InlineData("1E2", "100")]
    [InlineData("1e-2", "0.01")]
    [InlineData("1.5e3Ki", "1536000")]
    [InlineData("1e", "1000000000000000000")]
    [InlineData("1E", "1000000000000000000")]
    [InlineData("0.00000000005", "0.0000000001")]
    [InlineData("0.00000000004", "0")]
    [InlineData("-0.00000000005", "-0.0000000001")]
    [InlineData("1.23456789012345", "1.2345678901")]
    [InlineData("12345678901234567890123", "12345678901234567890123")]
    [InlineData("0e999999", "0")]
    [InlineData("1.5Gi", "1610612736")]
    [InlineData("1e+2", "100")]
    public async Task UnitsParseAmountAsync(string value, string expected)
    {
        var actual = await EvaluateInputAsync("sprintf(\"%v\", [units.parse(input.v)])", JsonSerializer.Serialize(value));

        Assert.Equal(expected, actual.GetValue<string>());
    }

    // Expected values are from OPA v1.22.2.
    [Theory]
    [InlineData("1.2kib", "1228")]
    [InlineData("-1.5k", "-1500")]
    [InlineData("0.3m", "300000")]
    [InlineData("123456789012345678901234567890", "123456789012345678899921813504")]
    [InlineData("1e25", "10000000000000000000000000")]
    [InlineData("1.1gib", "1181116006")]
    [InlineData("0.1eib", "115292150460684697")]
    [InlineData("1E", "1000000000000000000")]
    [InlineData("1e3kb", "1000000")]
    [InlineData("99999999999999999999.9k", "100000000000000000000000")]
    [InlineData("0", "0")]
    [InlineData("0.9", "0")]
    [InlineData("5.mb", "5000000")]
    [InlineData("2.3tb", "2300000000000")]
    [InlineData("1.005k", "1005")]
    public async Task UnitsParseBytesAmountAsync(string value, string expected)
    {
        var actual = await EvaluateInputAsync("sprintf(\"%v\", [units.parse_bytes(input.v)])", JsonSerializer.Serialize(value));

        Assert.Equal(expected, actual.GetValue<string>());
    }

    // Expected values are from OPA v1.22.2.
    [Theory]
    [InlineData("time.parse_duration_ns", "")]
    [InlineData("time.parse_duration_ns", "-")]
    [InlineData("time.parse_duration_ns", "1")]
    [InlineData("time.parse_duration_ns", "1.2.3d")]
    [InlineData("time.parse_duration_ns", "1 h")]
    [InlineData("time.parse_duration_ns", ".h")]
    [InlineData("time.parse_duration_ns", ".d")]
    [InlineData("time.parse_duration_ns", "1dd")]
    [InlineData("time.parse_duration_ns", "0d1")]
    [InlineData("time.parse_duration_ns", "1D")]
    [InlineData("time.parse_duration_ns", "1e3d")]
    [InlineData("time.parse_duration_ns", "106752d")]
    [InlineData("time.parse_duration_ns", "1x")]
    [InlineData("time.parse_duration_ns", "1x2d")]
    [InlineData("units.parse", "")]
    [InlineData("units.parse", "1 k")]
    [InlineData("units.parse", "k")]
    [InlineData("units.parse", "1-2")]
    [InlineData("units.parse", "1b")]
    [InlineData("units.parse", "1..2")]
    [InlineData("units.parse", ".")]
    [InlineData("units.parse", "-")]
    [InlineData("units.parse", "1kk")]
    [InlineData("units.parse", "+-1")]
    [InlineData("units.parse", "1e1e1")]
    [InlineData("units.parse", "--1")]
    [InlineData("units.parse_bytes", "")]
    [InlineData("units.parse_bytes", "1 k")]
    [InlineData("units.parse_bytes", "k")]
    [InlineData("units.parse_bytes", "1-2")]
    [InlineData("units.parse_bytes", "1b")]
    [InlineData("units.parse_bytes", "1..2")]
    [InlineData("units.parse_bytes", ".")]
    [InlineData("units.parse_bytes", "-")]
    [InlineData("units.parse_bytes", "1kk")]
    [InlineData("units.parse_bytes", "+-1")]
    [InlineData("units.parse_bytes", "1e1e1")]
    [InlineData("units.parse_bytes", "--1")]
    public async Task InvalidAmountAsync(string func, string value)
    {
        await Assert.ThrowsAsync<OpaBuiltinException>(() => EvaluateInputAsync($"{func}(input.v)", JsonSerializer.Serialize(value))
            );
    }

    // Expected values are from OPA v1.22.2.
    [Theory]
    [InlineData("::ffff:10.0.0.0/104", "10.0.0.0/8")]
    [InlineData("::ffff:10.0.0.1", "10.0.0.1/8")]
    public async Task CidrMergeMappedIpAsync(string value, string expected)
    {
        var actual = await EvaluateInputAsync("net.cidr_merge([input.v])", JsonSerializer.Serialize(value));

        AssertJson($"[\"{expected}\"]", actual);
    }

    // Expected values are from OPA v1.22.2.
    [Theory]
    [InlineData("a/", "a%2F")]
    [InlineData("/", "%2F")]
    [InlineData("a/b/c", "a%2Fb%2Fc")]
    [InlineData("a%", "a%25")]
    [InlineData("é", "%C3%A9")]
    [InlineData("😀", "%F0%9F%98%80")]
    [InlineData("a b+c", "a+b%2Bc")]
    [InlineData("AZaz09-_.~", "AZaz09-_.~")]
    [InlineData("!*()'", "%21%2A%28%29%27")]
    [InlineData("", "")]
    public async Task UrlQueryEncodeAsync(string value, string expected)
    {
        var json = JsonSerializer.Serialize(value);

        AssertJson(
            $$"""["{{expected}}", "k={{expected}}", "k={{expected}}&k={{expected}}"]""",
            await EvaluateInputAsync(
                """
                [
                    urlquery.encode(input.v),
                    urlquery.encode_object({"k": input.v}),
                    urlquery.encode_object({"k": [input.v, input.v]}),
                ]
                """,
                json
                )
            );
    }

    // Strings ending with a backslash as arguments, results and parts of collections.
    [Theory]
    [InlineData("input.v", """ "a\\" """, """ "a\\" """)]
    [InlineData("input.v", """ {"k\\":["a\\","b"]} """, """ {"k\\":["a\\","b"]} """)]
    [InlineData("urlquery.decode(input.v)", """ "a%5C" """, """ "a\\" """)]
    [InlineData("object.subset({x | some x in input.v}, {input.v[0]})", """ ["a\\","b\\\\"] """, "true")]
    [InlineData("object.subset(input.v, [input.v[0]])", """ ["a\\","b\\\\"] """, "true")]
    [InlineData(
        "json.patch({\"k\\\\\": input.v}, [{\"op\": \"add\", \"path\": \"/n\", \"value\": input.v[0]}])",
        """ ["a\\","b\\\\"] """,
        """ {"k\\":["a\\","b\\\\"],"n":"a\\"} """
        )]
    [InlineData("yaml.unmarshal(input.v)", """ "'k\\': ['a\\', b]" """, """ {"k\\":["a\\","b"]} """)]
    public async Task TrailingBackslashAsync(string expression, string value, string expected)
    {
        AssertJson(expected, await EvaluateInputAsync(expression, value));
    }

    // Evaluates expression with the value available as input.v.
    private async Task<JsonNode> EvaluateInputAsync(string expression, string value)
    {
        var src = $"""
            package sdk
            import rego.v1
            r := {expression}
            """;

        using var eval = await Build(src, "sdk/r", new WasmPolicyEngineOptions { StrictBuiltinErrors = true });

        return JsonNode.Parse(eval.EvaluateRaw($$"""{ "v": {{value}} }""", "sdk/r"))![0]!["result"]!;
    }

    // External data with the same shape as the internal set marker is still an array.
    [Theory]
    [InlineData("yaml.unmarshal(input.v.yaml).roles")]
    [InlineData("io.jwt.decode(input.v.jwt)[1].roles")]
    [InlineData("""io.jwt.decode_verify(input.v.jwt, {"secret": input.v.secret})[2].roles""")]
    public async Task ExternalDataIsNotSet(string expression)
    {
        const string roles = """[{"__rego_set":["admin"]}]""";
        const string secret = "0123456789abcdef0123456789abcdef";

        var payload = System.Text.Encoding.UTF8.GetBytes($$"""{"roles":{{roles}}}""");
        var token = $"{Encode("""{"alg":"HS256","typ":"JWT"}"""u8)}.{Encode(payload)}";
        var signature = HMACSHA256.HashData(System.Text.Encoding.UTF8.GetBytes(secret), System.Text.Encoding.UTF8.GetBytes(token));

        var input = new JsonObject
        {
            ["yaml"] = "roles: " + roles,
            ["jwt"] = $"{token}.{Encode(signature)}",
            ["secret"] = secret,
        };

        // Sets are returned as arrays of their elements, so a set would be ["admin"] here.
        AssertJson(roles, await EvaluateInputAsync(expression, input.ToJsonString()));

        static string Encode(ReadOnlySpan<byte> data) => Base64Url.EncodeToString(data);
    }

    private static void AssertJson(string expected, JsonNode? actual)
        => Assert.Equal(JsonNode.Parse(expected)!.ToJsonString(), actual!.ToJsonString());

    [Fact]
    public async Task GraphReachablePaths2()
    {
        var src = """
            package sdk
            import rego.v1
            r := result if {
            	graph.reachable_paths(input.graph, input.initial, result)
            }
            """;

        var opts = new WasmPolicyEngineOptions { StrictBuiltinErrors = true };
        opts.ConfigureBuiltins(p => p.DefaultBuiltins = new DefaultOpaImportsAbi());

        using var eval = await Build(src, "sdk/r", opts);

        var result = eval.EvaluateRaw(
            """{ "graph": { "a": ["b"], "b": ["c"], "c": ["a"] }, "initial": ["a"] }""",
            "sdk/r"
            );

        Assert.Equal("""[{"result":[["a","b","c"]]}]""", result);
    }
}