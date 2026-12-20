using System.Diagnostics.CodeAnalysis;
using SharedKernel.CodeAnalysis;

namespace SharedKernel.Results;

/// <summary>
/// Factory contract of <see cref="Result"/> and <see cref="Result{T}"/>, so generic code such as an open-generic
/// pipeline behavior can short-circuit with a failure of the concrete result shape.
/// </summary>
/// <remarks>The outcome members come from <see cref="IResultLike"/>.</remarks>
/// <typeparam name="TSelf">The implementing result type.</typeparam>
public interface IResultLike<TSelf> : IResultLike
    where TSelf : IResultLike<TSelf>
{
    /// <summary>Creates a failure from an existing error; the status is derived from <see cref="ResultError.Code"/>.</summary>
    /// <param name="resultError">The error to carry.</param>
    /// <returns>The failed result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resultError"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The error is an invalid error without field details.</exception>
    static abstract TSelf FromError(ResultError resultError);

    /// <summary>Creates an invalid result with one field message.</summary>
    /// <param name="detail">The summary of the failure.</param>
    /// <param name="field">The invalid field.</param>
    /// <param name="message">The message for the field.</param>
    /// <returns>The invalid result.</returns>
    static abstract TSelf Invalid(string detail, string field, string message);

    /// <summary>Creates an invalid result with messages per field.</summary>
    /// <param name="detail">The summary of the failure.</param>
    /// <param name="validationErrors">The messages per field; must not be empty.</param>
    /// <returns>The invalid result.</returns>
    static abstract TSelf Invalid(string detail, IReadOnlyDictionary<string, string[]> validationErrors);

    /// <summary>Creates a not-found result.</summary>
    /// <param name="detail">The summary of the failure.</param>
    /// <returns>The not-found result.</returns>
    static abstract TSelf NotFound(string detail);

    /// <summary>Creates an unauthorized result.</summary>
    /// <param name="detail">The summary of the failure.</param>
    /// <returns>The unauthorized result.</returns>
    static abstract TSelf Unauthorized(string detail);

    /// <summary>Creates a forbidden result.</summary>
    /// <param name="detail">The summary of the failure.</param>
    /// <returns>The forbidden result.</returns>
    static abstract TSelf Forbidden(string detail);

    /// <summary>Creates a conflict result.</summary>
    /// <param name="detail">The summary of the failure.</param>
    /// <returns>The conflict result.</returns>
    static abstract TSelf Conflict(string detail);

    /// <summary>Creates a generic error result.</summary>
    /// <param name="detail">The summary of the failure.</param>
    /// <returns>The error result.</returns>
    [SuppressMessage(RuleCategories.Naming, RuleIds.CA1716, Justification = "Mirrors Result.Error; the member is only reachable through a generic constraint.")]
    static abstract TSelf Error(string detail);

    /// <summary>Creates a critical error result.</summary>
    /// <param name="detail">The summary of the failure.</param>
    /// <returns>The critical error result.</returns>
    static abstract TSelf CriticalError(string detail);

    /// <summary>Creates an unavailable result.</summary>
    /// <param name="detail">The summary of the failure.</param>
    /// <returns>The unavailable result.</returns>
    static abstract TSelf Unavailable(string detail);
}
