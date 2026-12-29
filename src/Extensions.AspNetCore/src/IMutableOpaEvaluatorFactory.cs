using OpaDotNet.Wasm;

namespace OpaDotNet.Extensions.AspNetCore;

/// <summary>
/// Evaluator factory whose policy bundle can be replaced.
/// </summary>
public interface IMutableOpaEvaluatorFactory : IOpaEvaluatorFactory
{
    /// <summary>
    /// Replaces the policy bundle. Evaluators created before the call keep using the previous one.
    /// </summary>
    /// <param name="source">Compiled policy bundle.</param>
    /// <param name="options">Evaluation engine options.</param>
    void UpdatePolicy(Stream source, WasmPolicyEngineOptions options);
}