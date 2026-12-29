using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;

namespace OpaDotNet.Extensions.AspNetCore.Tests;

public class OpaPolicyHandlerTests
{
    [Fact]
    public async Task AsyncEvaluationFailureIsLoggedAndNotAuthorized()
    {
        var logger = new FakeLogger<OpaPolicyHandler>();
        var handler = new OpaPolicyHandler(new FailingService(), Options.Create(new OpaAuthorizationOptions()), logger);
        var context = new AuthorizationHandlerContext([new OpaPolicyRequirement("ep")], new(), new DefaultHttpContext());

        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);

        var error = Assert.Single(logger.Collector.GetSnapshot(), p => p.Level == LogLevel.Error);
        Assert.IsType<InvalidOperationException>(error.Exception);
    }

    private sealed class FailingService : IOpaPolicyService
    {
        public async ValueTask<bool> EvaluatePredicate<TInput>(
            TInput input,
            string entrypoint,
            CancellationToken cancellationToken)
        {
            await Task.Yield();
            throw new InvalidOperationException("Evaluation failed");
        }

        public ValueTask<TOutput> Evaluate<TInput, TOutput>(TInput input, string entrypoint, CancellationToken cancellationToken)
            where TOutput : notnull => throw new NotSupportedException();

        public ValueTask<string> EvaluateRaw(
            ReadOnlyMemory<char> inputJson,
            string entrypoint,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}