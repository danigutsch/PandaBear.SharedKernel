using SharedKernel.Results;

namespace SharedKernel.Mediator;

/// <summary>Maps a result status to its lowercase snake_case value for <see cref="MediatorTelemetry.TagResultStatus"/>.</summary>
internal static class ResultStatusTagValues
{
    /// <summary>Gets the tag value of a status; a status outside the known set is <c>unknown</c>.</summary>
    /// <param name="status">The result status.</param>
    /// <returns>The bounded tag value.</returns>
    internal static string Get(ResultStatus status) => status switch
    {
        ResultStatus.Ok => "ok",
        ResultStatus.Created => "created",
        ResultStatus.Accepted => "accepted",
        ResultStatus.NoContent => "no_content",
        ResultStatus.Invalid => "invalid",
        ResultStatus.Unauthorized => "unauthorized",
        ResultStatus.Forbidden => "forbidden",
        ResultStatus.NotFound => "not_found",
        ResultStatus.Conflict => "conflict",
        ResultStatus.Error => "error",
        ResultStatus.CriticalError => "critical_error",
        ResultStatus.Unavailable => "unavailable",
        _ => "unknown",
    };
}
