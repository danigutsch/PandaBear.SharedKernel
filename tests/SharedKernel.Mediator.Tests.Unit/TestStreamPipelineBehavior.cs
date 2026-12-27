namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Stream pipeline behavior that returns the next stream unchanged.
/// </summary>
internal sealed class TestStreamPipelineBehavior : IStreamPipelineBehavior<TestStreamRequest, string>
{
    /// <inheritdoc />
    public IAsyncEnumerable<string> Handle(TestStreamRequest request, StreamHandlerContinuation<string> next, CancellationToken ct)
    {
        return next();
    }
}
