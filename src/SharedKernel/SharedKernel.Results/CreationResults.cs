namespace SharedKernel.Results;

/// <summary>
/// Contains the error that every create shares, whatever it creates, when the caller chooses the identifier of the new record.
/// </summary>
/// <remarks>
/// A create that takes a caller-sent identifier is repeatable: a repeat of the same request finds the record and must not
/// create a second one. The repeat is a conflict (HTTP 409) with its own code, so the caller can tell it from any other
/// conflict, load the record instead, and carry on.
/// </remarks>
public static class CreationResults
{
    /// <summary>The detail of the error. It names no identifier and no record.</summary>
    public const string AlreadyCreatedMessage = "A record with this identifier already exists. Load it instead of creating it again.";

    /// <summary>Indicates that the identifier the caller chose already names a record, so the request is a repeat.</summary>
    /// <returns>A conflict with the code <see cref="ResultErrorCodes.AlreadyCreated"/>.</returns>
    public static Result AlreadyCreated() => Result.Conflict(AlreadyCreatedMessage, ResultErrorCodes.AlreadyCreated);

    /// <summary>Indicates that the identifier the caller chose already names a record, for a create that returns a value.</summary>
    /// <typeparam name="T">The success value type of the create.</typeparam>
    /// <returns>A conflict with the code <see cref="ResultErrorCodes.AlreadyCreated"/>.</returns>
    public static Result<T> AlreadyCreated<T>()
        where T : notnull => Result.Conflict<T>(AlreadyCreatedMessage, ResultErrorCodes.AlreadyCreated);
}
