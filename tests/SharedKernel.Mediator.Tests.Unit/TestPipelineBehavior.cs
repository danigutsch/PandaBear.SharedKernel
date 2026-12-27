namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Request pipeline behavior that returns the next handler's result unchanged.
/// </summary>
internal sealed class TestPipelineBehavior : IPipelineBehavior<TestQuery, string>
{
    /// <inheritdoc />
    public async ValueTask<string> Handle(TestQuery request, RequestHandlerContinuation<string> next, CancellationToken ct)
    {
        return await next();
    }
}
