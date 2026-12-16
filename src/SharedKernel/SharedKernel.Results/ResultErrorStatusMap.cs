namespace SharedKernel.Results;

/// <summary>Maps the codes of <see cref="ResultErrorCodes"/> to the failure status of a result.</summary>
internal static class ResultErrorStatusMap
{
    /// <summary>Gets the failure status of a code of <see cref="ResultErrorCodes"/>.</summary>
    /// <param name="code">The error code.</param>
    /// <returns>The failure status, or <see langword="null"/> for a code of the application.</returns>
    public static ResultStatus? Find(string code) => code switch
    {
        ResultErrorCodes.Invalid => ResultStatus.Invalid,
        ResultErrorCodes.NotFound => ResultStatus.NotFound,
        ResultErrorCodes.Unauthorized => ResultStatus.Unauthorized,
        ResultErrorCodes.Forbidden => ResultStatus.Forbidden,
        ResultErrorCodes.Conflict or ResultErrorCodes.ConcurrencyConflict or ResultErrorCodes.AlreadyCreated => ResultStatus.Conflict,
        ResultErrorCodes.Error => ResultStatus.Error,
        ResultErrorCodes.CriticalError => ResultStatus.CriticalError,
        ResultErrorCodes.Unavailable => ResultStatus.Unavailable,
        _ => null,
    };

    /// <summary>Gets the failure status of an error, validating that invalid errors carry field details.</summary>
    /// <param name="error">The error; must not be null.</param>
    /// <param name="paramName">The parameter name reported when the error is invalid.</param>
    /// <returns>The failure status.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="error"/> is invalid without validation error details.</exception>
    public static ResultStatus GetFailureStatus(ResultError error, string paramName)
    {
        if (error.Status is ResultStatus.Invalid && (error.ValidationErrors is null || error.ValidationErrors.Count == 0))
        {
            throw new ArgumentException(ResultInvariantMessages.ValidationErrorsMustContainFieldDetails, paramName);
        }

        return error.Status;
    }
}
