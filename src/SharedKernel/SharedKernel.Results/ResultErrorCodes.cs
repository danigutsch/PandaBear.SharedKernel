namespace SharedKernel.Results;

/// <summary>
/// Stable machine-readable error codes for result failures.
/// </summary>
public static class ResultErrorCodes
{
    /// <summary>
    /// Generic invalid request or validation failure.
    /// </summary>
    public const string Invalid = "invalid";

    /// <summary>
    /// Requested resource was not found.
    /// </summary>
    public const string NotFound = "not_found";

    /// <summary>
    /// Caller is not authenticated.
    /// </summary>
    public const string Unauthorized = "unauthorized";

    /// <summary>
    /// Caller is authenticated but not allowed.
    /// </summary>
    public const string Forbidden = "forbidden";

    /// <summary>
    /// Current resource state conflicts with the requested change.
    /// </summary>
    public const string Conflict = "conflict";

    /// <summary>
    /// The resource changed or was removed since the caller read it (an optimistic-concurrency conflict); the caller can reload it and try
    /// again. A failure with this code has <see cref="ResultStatus.Conflict"/>, like <see cref="Conflict"/>, so callers that only look at the
    /// status treat both alike, while callers that must tell a stale version apart compare the code instead of the message.
    /// </summary>
    public const string ConcurrencyConflict = "concurrency_conflict";

    /// <summary>
    /// The identifier that the caller chose for a new record already names a record, so the request is a repeat. A failure with
    /// this code has <see cref="ResultStatus.Conflict"/>, like <see cref="Conflict"/>, so callers that only look at the status treat both
    /// alike, while a caller that must tell a repeated create from any other conflict compares the code. See <see cref="CreationResults"/>.
    /// </summary>
    public const string AlreadyCreated = "already_created";

    /// <summary>
    /// Generic processing failure.
    /// </summary>
    public const string Error = "error";

    /// <summary>
    /// Critical unrecoverable failure.
    /// </summary>
    public const string CriticalError = "critical_error";

    /// <summary>
    /// Required dependency or service is unavailable.
    /// </summary>
    public const string Unavailable = "unavailable";
}
