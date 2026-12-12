using System.Globalization;

namespace SharedKernel.Results;

/// <summary>
/// Creates the invalid results of common field rules, each with one stable message on the field, so error factories state the rule and
/// the field instead of writing the message.
/// </summary>
/// <remarks>
/// Every result has <see cref="ResultStatus.Invalid"/>, the code <see cref="ResultErrorCodes.Invalid"/>, one message on
/// <c>field</c>, and that message as its detail. The message starts with <c>label</c>, or with <c>field</c> when no label is given, so
/// pass a label when the field key is not the words a reader should see. Messages are invariant English and never contain the input.
/// The bundled error-catalog generator documents a factory that returns one of these calls with the message as its detail template.
/// </remarks>
public static class InvalidField
{
    /// <summary>Creates the failure for a missing value: "<c>{label} is required.</c>"</summary>
    /// <param name="field">The field key, such as <c>BirthDate</c>.</param>
    /// <param name="label">The words for the field in the message, such as <c>Birth date</c>; defaults to <paramref name="field"/>.</param>
    /// <returns>The invalid result.</returns>
    /// <exception cref="ArgumentException"><paramref name="field"/> is null, empty or blank, or <paramref name="label"/> is empty or blank.</exception>
    public static Result Required(string field, string? label = null) =>
        Create(field, $"{Label(field, label)} is required.");

    /// <summary>Creates the failure for text longer than allowed: "<c>{label} cannot exceed {maxLength} characters.</c>"</summary>
    /// <param name="field">The field key.</param>
    /// <param name="maxLength">The longest allowed length.</param>
    /// <param name="label">The words for the field in the message; defaults to <paramref name="field"/>.</param>
    /// <returns>The invalid result.</returns>
    /// <exception cref="ArgumentException"><paramref name="field"/> is null, empty or blank, or <paramref name="label"/> is empty or blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxLength"/> is negative.</exception>
    public static Result TooLong(string field, int maxLength, string? label = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxLength);
        return Create(field, string.Create(CultureInfo.InvariantCulture, $"{Label(field, label)} cannot exceed {maxLength} characters."));
    }

    /// <summary>Creates the failure for text shorter than required: "<c>{label} must be at least {minLength} characters.</c>"</summary>
    /// <param name="field">The field key.</param>
    /// <param name="minLength">The shortest allowed length; at least 1.</param>
    /// <param name="label">The words for the field in the message; defaults to <paramref name="field"/>.</param>
    /// <returns>The invalid result.</returns>
    /// <exception cref="ArgumentException"><paramref name="field"/> is null, empty or blank, or <paramref name="label"/> is empty or blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="minLength"/> is less than 1.</exception>
    public static Result TooShort(string field, int minLength, string? label = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minLength);
        return Create(field, string.Create(CultureInfo.InvariantCulture, $"{Label(field, label)} must be at least {minLength} characters."));
    }

    /// <summary>Creates the failure for a value outside a closed set, such as an undefined enum value: "<c>{label} must be a defined selection.</c>"</summary>
    /// <param name="field">The field key.</param>
    /// <param name="label">The words for the field in the message; defaults to <paramref name="field"/>.</param>
    /// <returns>The invalid result.</returns>
    /// <exception cref="ArgumentException"><paramref name="field"/> is null, empty or blank, or <paramref name="label"/> is empty or blank.</exception>
    public static Result NotDefined(string field, string? label = null) =>
        Create(field, $"{Label(field, label)} must be a defined selection.");

    /// <summary>
    /// Creates the failure for a value outside an inclusive range: "<c>{label} must be between {minimum} and {maximum}.</c>", with both
    /// bounds formatted in the invariant culture. Put a unit in the label, such as <c>Height (cm)</c>.
    /// </summary>
    /// <typeparam name="T">The value type, such as <see cref="int"/> or <see cref="decimal"/>.</typeparam>
    /// <param name="field">The field key.</param>
    /// <param name="minimum">The smallest allowed value.</param>
    /// <param name="maximum">The largest allowed value.</param>
    /// <param name="label">The words for the field in the message; defaults to <paramref name="field"/>.</param>
    /// <returns>The invalid result.</returns>
    /// <exception cref="ArgumentException"><paramref name="field"/> is null, empty or blank, or <paramref name="label"/> is empty or blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maximum"/> is less than <paramref name="minimum"/>.</exception>
    public static Result OutOfRange<T>(string field, T minimum, T maximum, string? label = null)
        where T : struct, IComparable<T>, IFormattable
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximum, minimum);
        return Create(field, string.Create(CultureInfo.InvariantCulture, $"{Label(field, label)} must be between {minimum} and {maximum}."));
    }

    private static string Label(string field, string? label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        if (label is null)
        {
            return field;
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        return label;
    }

    private static Result Create(string field, string message) => Result.Invalid(message, field, message);
}
