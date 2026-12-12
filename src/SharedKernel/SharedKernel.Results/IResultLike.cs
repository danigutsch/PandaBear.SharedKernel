using System.Diagnostics.CodeAnalysis;

namespace SharedKernel.Results;

/// <summary>
/// Outcome of <see cref="Result"/> and <see cref="Result{T}"/>, so generic code such as a pipeline behavior or telemetry can read
/// the status of any response without knowing its value type.
/// </summary>
/// <remarks>
/// <see cref="Result"/> and <see cref="Result{T}"/> are the intended implementers; the interface is not an extension
/// point.
/// <para>
/// A <see langword="default"/> instance of either struct was never produced by an operation, so it is invalid. Its
/// <see cref="Status"/> is <see cref="ResultStatus.Unknown"/>, <see cref="IsSuccess"/> and <see cref="IsFailure"/> are both
/// <see langword="false"/>, and <c>Match</c> throws <see cref="InvalidOperationException"/>. Generic code should test
/// <see cref="IsSuccess"/> for the success path and treat every other state as not successful; <c>!IsFailure</c> does not mean success.
/// </para>
/// </remarks>
public interface IResultLike
{
    /// <summary>Gets the status of the result.</summary>
    ResultStatus Status { get; }

    /// <summary>Gets a value indicating whether the result is successful.</summary>
    bool IsSuccess { get; }

    /// <summary>Gets a value indicating whether the result is a failure.</summary>
    bool IsFailure { get; }

    /// <summary>Gets the error of a failed result, or <see langword="null"/> when the result is not a failure.</summary>
    ResultError? ErrorDetails { get; }

    /// <summary>Gets the error of a failed result.</summary>
    /// <param name="currentError">The error when the result is a failure; otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the result is a failure.</returns>
    bool TryGetError([NotNullWhen(true)] out ResultError? currentError);
}
