namespace SharedKernel.Mediator;

/// <summary>
/// Stops a request whose caller has already cancelled it, before any later behavior or the handler does work, by throwing
/// <see cref="OperationCanceledException"/> for the request's token.
/// </summary>
/// <remarks>
/// The package assembly is not a mediator module, so the generator does not discover this class. Derive a sealed class in your own module
/// assembly and place it first in the pipeline (see the package README).
/// </remarks>
/// <typeparam name="TRequest">The mediator request type.</typeparam>
/// <typeparam name="TResponse">The mediator response type.</typeparam>
public class CancellationGuardBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    /// <inheritdoc />
    public async ValueTask<TResponse> Handle(TRequest request, RequestHandlerContinuation<TResponse> next, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(next);

        ct.ThrowIfCancellationRequested();
        return await next().ConfigureAwait(false);
    }
}
