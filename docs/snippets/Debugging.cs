// ReSharper disable RedundantUsingDirective

#pragma warning disable CS0105

using OpaDotNet.Compilation.Abstractions;
using OpaDotNet.Compilation.Cli;

#region PrintUsings

using OpaDotNet.Wasm;
using OpaDotNet.Wasm.Builtins;

#endregion

#region UpdateDataUsings

using OpaDotNet.Wasm;
using OpaDotNet.Wasm.Features;

#endregion

#pragma warning restore CS0105

namespace Snippets;

public partial class DocSamples
{
    #region PrintPrinter

    public class PolicyPrinter(TextWriter output) : IOpaCustomBuiltins, IOpaCustomPrinter
    {
        public void Print(IEnumerable<string> args) => output.WriteLine(string.Join(" ", args));
    }

    #endregion

    [Fact]
    public async Task PrintStatements()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var output = new StringWriter();

        await using var policy = await new RegoCliCompiler().CompileFileAsync(
            "evaluation/print.rego",
            new(),
            cancellationToken
            );

        #region PrintEvaluate

        var options = new WasmPolicyEngineOptions();
        options.ConfigureBuiltins(p => p.CustomBuiltins.Add(new PolicyPrinter(output)));

        using var engine = OpaBundleEvaluatorFactory.Create(policy, options);

        // "user:" "alice" "roles:" ["admin","dev"]
        engine.EvaluatePredicate(new { user = "alice", roles = new[] { "admin", "dev" } });

        // "user:" "roles:" ["admin"]
        engine.EvaluatePredicate(new { roles = new[] { "admin" } });

        #endregion

        Assert.Equal(
            ["\"user:\" \"alice\" \"roles:\" [\"admin\",\"dev\"]", "\"user:\" \"roles:\" [\"admin\"]"],
            output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            );

        // Undefined argument doesn't make the rule undefined.
        Assert.True(engine.EvaluatePredicate(new { roles = new[] { "admin" } }).Result);
    }

    [Fact]
    public async Task UpdateData()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var policy = await new RegoCliCompiler().CompileFileAsync(
            "evaluation/roles.rego",
            new(),
            cancellationToken
            );

        using var engine = OpaBundleEvaluatorFactory.Create(policy);

        #region UpdateData

        engine.SetDataFromRawJson("""{ "users": { "alice": { "role": "admin" } } }""");

        if (!engine.TryGetFeature<IUpdateDataFeature>(out var data))
            throw new NotSupportedException("Policy ABI 1.3 or newer is required");

        // Add a new user: { "users": { "alice": { "role": "admin" }, "bob": { "role": "dev" } } }
        data.UpdateDataPath("""{ "role": "dev" }""", ["users", "bob"]);

        // Replace a single value. Strings must be quoted, because it's JSON.
        data.UpdateDataPath("\"admin\"", ["users", "bob", "role"]);

        // Remove a user.
        data.RemoveDataPath(["users", "alice"]);

        #endregion

        Assert.True(engine.EvaluatePredicate(new { user = "bob" }).Result);
        Assert.False(engine.EvaluatePredicate(new { user = "alice" }).Result);

        // Array elements can't be updated. SetData* restores the evaluator after the failure.
        data.UpdateDataPath("[1, 2]", ["array"]);
        Assert.Throws<OpaEvaluationException>(() => data.UpdateDataPath("3", ["array", "0"]));

        engine.SetDataFromRawJson("""{ "users": {} }""");
        data.UpdateDataPath("\"admin\"", ["users", "carol", "role"]);
        Assert.True(engine.EvaluatePredicate(new { user = "carol" }).Result);
    }
}