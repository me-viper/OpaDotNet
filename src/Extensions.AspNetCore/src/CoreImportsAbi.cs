using Microsoft.Extensions.Logging.Abstractions;

using OpaDotNet.Wasm;

namespace OpaDotNet.Extensions.AspNetCore;

/// <summary>
/// Default implementation of OPA built-ins for ASP.NET Core. Writes output of <c>print</c> and built-in errors to the log.
/// </summary>
/// <param name="logger">Logger.</param>
/// <param name="timeProvider">Provides current time to the policies.</param>
public class CoreImportsAbi(ILogger<CoreImportsAbi> logger, TimeProvider timeProvider) : DefaultOpaImportsAbi
{
    internal CoreImportsAbi() : this(NullLogger<CoreImportsAbi>.Instance, TimeProvider.System)
    {
    }

    /// <inheritdoc />
    protected override DateTimeOffset Now() => timeProvider.GetUtcNow();

    /// <inheritdoc />
    public override void Print(IEnumerable<string> args) => logger.LogDebug("{Message}", string.Join(", ", args));

    /// <inheritdoc />
    protected override bool OnError(BuiltinContext context, Exception ex)
    {
        logger.LogError(ex, "Failed to evaluate {Function}", context.FunctionName);
        return base.OnError(context, ex);
    }
}