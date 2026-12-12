using SharedKernel.Results;

namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>Provides the result-returning requests and the derived behavior used by the activity result-status tests.</summary>
internal static class ActivityResultTestTypes
{
    /// <summary>A request that produces a <see cref="Result"/>.</summary>
    internal sealed record Archive : IRequest<Result>;

    /// <summary>A request that produces a <see cref="Result{T}"/>.</summary>
    internal sealed record Load : IRequest<Result<string>>;

    /// <summary>The activity behavior as a module assembly declares it, to prove the runtime class can be derived.</summary>
    /// <typeparam name="TRequest">The request type.</typeparam>
    /// <typeparam name="TResponse">The response type.</typeparam>
    [PipelineOrder(PipelineStage.Observability)]
    internal sealed class ModuleActivityBehavior<TRequest, TResponse> : ActivityBehavior<TRequest, TResponse>
        where TRequest : IRequest<TResponse>;

    /// <summary>Creates a result with the given status.</summary>
    /// <param name="status">The status; any status not listed becomes unavailable.</param>
    /// <returns>The result.</returns>
    internal static Result Create(ResultStatus status) => status switch
    {
        ResultStatus.Ok => Result.Ok(),
        ResultStatus.Accepted => Result.Accepted(),
        ResultStatus.NoContent => Result.NoContent(),
        ResultStatus.Invalid => Result.Invalid("Invalid.", "name", "Name is required."),
        ResultStatus.Unauthorized => Result.Unauthorized("Unauthorized."),
        ResultStatus.Forbidden => Result.Forbidden("Forbidden."),
        ResultStatus.NotFound => Result.NotFound("Not found."),
        ResultStatus.Conflict => Result.Conflict("Conflict."),
        ResultStatus.Error => Result.Error("Error."),
        ResultStatus.CriticalError => Result.CriticalError("Critical."),
        _ => Result.Unavailable("Unavailable."),
    };
}
