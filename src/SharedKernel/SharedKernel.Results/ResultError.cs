using System.Collections.ObjectModel;

namespace SharedKernel.Results;

/// <summary>
/// Represents error details for a failed result.
/// </summary>
public sealed class ResultError : IEquatable<ResultError>
{
    private readonly IReadOnlyDictionary<string, IReadOnlyList<string>>? validationErrors;
    private const string ValidationErrorMessagesMustBeProvidedMessage = "Validation error message lists must be non-empty.";
    private const string ValidationErrorMessagesMustNotContainNullOrWhitespaceMessage = "Validation error messages must be non-empty.";

    /// <summary>
    /// Initializes a new instance of the <see cref="ResultError"/> class. The status follows from the code: a code that is not one of
    /// <see cref="ResultErrorCodes"/> makes a <see cref="ResultStatus.Error"/>. The error of <see cref="Result.Conflict(string, string)"/> is
    /// a conflict with a code of the application.
    /// </summary>
    /// <param name="detail">Specific explanation of the problem instance.</param>
    /// <param name="code">Stable machine-readable error code.</param>
    /// <param name="validationErrors">Optional validation errors keyed by field name.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="detail"/> or <paramref name="code"/> is <see langword="null"/>, empty, or white-space.</exception>
    public ResultError(
        string detail,
        string code = ResultErrorCodes.Error,
        IReadOnlyDictionary<string, string[]>? validationErrors = null)
        : this(detail, code, CloneValidationErrors(validationErrors), status: null)
    {
    }

    private ResultError(
        string detail,
        string code,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? validationErrors,
        ResultStatus? status)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(detail);
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        Detail = detail;
        Code = code;
        Status = status ?? ResultErrorStatusMap.Find(code) ?? ResultStatus.Error;
        this.validationErrors = validationErrors;
    }

    /// <summary>Creates a conflict with a code of the application.</summary>
    /// <param name="detail">Specific explanation of the problem instance.</param>
    /// <param name="code">Stable machine-readable error code.</param>
    /// <returns>The error.</returns>
    /// <exception cref="ArgumentException">An argument is null, empty or white space, or the code belongs to another status.</exception>
    internal static ResultError CreateConflict(string detail, string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        return ResultErrorStatusMap.Find(code) is null or ResultStatus.Conflict
            ? new ResultError(detail, code, validationErrors: null, ResultStatus.Conflict)
            : throw new ArgumentException("A conflict cannot take the code of another status.", nameof(code));
    }

    /// <summary>
    /// Gets the stable machine-readable error code.
    /// </summary>
    public string Code { get; }

    /// <summary>
    /// Gets the failure status of a result that carries this error.
    /// </summary>
    public ResultStatus Status { get; }

    /// <summary>
    /// Gets specific explanation of the problem instance.
    /// </summary>
    public string Detail { get; }

    /// <summary>
    /// Gets validation errors keyed by field name.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>>? ValidationErrors => validationErrors;

    /// <inheritdoc />
    public bool Equals(ResultError? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return Status == other.Status
            && string.Equals(Code, other.Code, StringComparison.Ordinal)
            && string.Equals(Detail, other.Detail, StringComparison.Ordinal)
            && ValidationErrorsEqual(validationErrors, other.validationErrors);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is ResultError other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Status);
        hash.Add(Code, StringComparer.Ordinal);
        hash.Add(Detail, StringComparer.Ordinal);

        if (validationErrors is not null)
        {
            foreach (var (field, messages) in validationErrors.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
            {
                hash.Add(field, StringComparer.Ordinal);

                foreach (var message in messages)
                {
                    hash.Add(message, StringComparer.Ordinal);
                }
            }
        }

        return hash.ToHashCode();
    }

    /// <inheritdoc />
    public override string ToString() => $"{Code}: {Detail}";

    private static bool ValidationErrorsEqual(
        IReadOnlyDictionary<string, IReadOnlyList<string>>? left,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null || left.Count != right.Count)
        {
            return false;
        }

        foreach (var (field, leftMessages) in left)
        {
            if (!right.TryGetValue(field, out var rightMessages))
            {
                return false;
            }

            if (!leftMessages.SequenceEqual(rightMessages, StringComparer.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static ReadOnlyDictionary<string, IReadOnlyList<string>>? CloneValidationErrors(
        IReadOnlyDictionary<string, string[]>? validationErrors)
    {
        if (validationErrors is null)
        {
            return null;
        }

        var clone = new Dictionary<string, IReadOnlyList<string>>(validationErrors.Count, StringComparer.Ordinal);
        foreach (var (field, messages) in validationErrors)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(field);
            ArgumentNullException.ThrowIfNull(messages);

            if (messages.Length == 0)
            {
                throw new ArgumentOutOfRangeException(nameof(validationErrors), ValidationErrorMessagesMustBeProvidedMessage);
            }

            if (messages.Any(static message => string.IsNullOrWhiteSpace(message)))
            {
                throw new ArgumentOutOfRangeException(nameof(validationErrors), ValidationErrorMessagesMustNotContainNullOrWhitespaceMessage);
            }

            clone[field] = Array.AsReadOnly([.. messages]);
        }

        return new ReadOnlyDictionary<string, IReadOnlyList<string>>(clone);
    }
}
