namespace SharedKernel.Results;

/// <summary>
/// Reads the status of <see cref="Result"/> and <see cref="Result{T}"/> without knowing the value type, for SharedKernel packages that
/// observe any response, such as the mediator activity behavior.
/// </summary>
internal interface IResultStatus
{
    /// <summary>Gets the status of the result.</summary>
    ResultStatus Status { get; }
}
