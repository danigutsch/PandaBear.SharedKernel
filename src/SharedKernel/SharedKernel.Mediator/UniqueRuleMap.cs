using System.Diagnostics.CodeAnalysis;
using SharedKernel.Results;

namespace SharedKernel.Mediator;

/// <summary>
/// Maps the application rule names carried by <see cref="BuildingBlocks.UniqueConstraintViolationException"/> to the failure that a caller
/// gets: a field error, or a conflict with a code and a message. Configure it once at startup through
/// <see cref="UniqueViolationServiceCollectionExtensions.AddUniqueViolationHandling(Microsoft.Extensions.DependencyInjection.IServiceCollection, Action{UniqueRuleMap})"/>.
/// </summary>
/// <remarks>
/// The map is meant to be filled during startup and only read afterwards; it is not synchronized for concurrent writes.
/// Rule names are compared ordinally.
/// </remarks>
public sealed class UniqueRuleMap
{
    /// <summary>The fixed summary of the validation result for a rule mapped to a field error.</summary>
    public const string ValidationDetail = "One or more validation errors occurred.";

    private readonly Dictionary<string, ResultError> rules = new(StringComparer.Ordinal);

    /// <summary>Maps a rule to a field error: the caller entered a value that is already taken and can choose another one.</summary>
    /// <param name="rule">The application-defined rule name, as thrown in the exception.</param>
    /// <param name="field">The field the validation failure names.</param>
    /// <param name="message">The fixed, caller-authored message for the field.</param>
    /// <returns>This map, for chaining.</returns>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="rule"/>, <paramref name="field"/> or <paramref name="message"/> is <see langword="null"/>, empty or white space,
    /// or when <paramref name="rule"/> is already mapped.
    /// </exception>
    public UniqueRuleMap AddFieldError(string rule, string field, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rule);
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        return Map(rule, Result.Invalid(ValidationDetail, field, message));
    }

    /// <summary>
    /// Maps a rule to a conflict with a code, so the caller can tell it from any other conflict. Use it for the key of a record whose ID the
    /// caller sends: a repeated create violates the key, and the caller then loads the record that already exists.
    /// </summary>
    /// <param name="rule">The application-defined rule name, as thrown in the exception.</param>
    /// <param name="code">The stable machine-readable code, for example <c>already_created</c>.</param>
    /// <param name="message">The fixed, caller-authored message.</param>
    /// <returns>This map, for chaining.</returns>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="rule"/>, <paramref name="code"/> or <paramref name="message"/> is <see langword="null"/>, empty or white space,
    /// when <paramref name="code"/> is the <see cref="ResultErrorCodes"/> code of another status, or when <paramref name="rule"/> is already
    /// mapped.
    /// </exception>
    public UniqueRuleMap AddConflict(string rule, string code, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rule);
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        return Map(rule, Result.Conflict(message, code));
    }

    /// <summary>Looks up the error of a rule.</summary>
    /// <param name="rule">The rule name.</param>
    /// <param name="error">The mapped error when found.</param>
    /// <returns><see langword="true"/> when the rule is mapped.</returns>
    internal bool TryGet(string rule, [NotNullWhen(true)] out ResultError? error) => rules.TryGetValue(rule, out error);

    private UniqueRuleMap Map(string rule, Result failure)
    {
        if (failure.TryGetError(out var error) && !rules.TryAdd(rule, error))
        {
            throw new ArgumentException("The unique rule is already mapped.", nameof(rule));
        }

        return this;
    }
}
