using System.Net;

namespace SharedKernel.HttpClients;

/// <summary>
/// Represents the outcome of an HTTP request that materializes a response value.
/// </summary>
/// <typeparam name="TValue">The materialized response contract type.</typeparam>
public sealed record HttpOutcome<TValue>
{
    /// <summary>
    /// Gets the outcome kind.
    /// </summary>
    public required HttpOutcomeKind Kind { get; init; }

    /// <summary>
    /// Gets the HTTP status code retained by the outcome, or <see langword="null" /> when unavailable.
    /// </summary>
    public HttpStatusCode? StatusCode { get; init; }

    /// <summary>
    /// Gets the materialized value when the request succeeded.
    /// </summary>
    public TValue? Value { get; init; }

    /// <summary>
    /// Gets the response ETag header exactly as received, including any weak-validator prefix, when retained for a successful outcome.
    /// </summary>
    public string? ETag { get; init; }

    /// <summary>
    /// Gets the response Location header when retained for a successful outcome.
    /// </summary>
    public Uri? Location { get; init; }

    /// <summary>
    /// Gets usable field or model validation errors parsed from an HTTP 400 response.
    /// </summary>
    public IReadOnlyDictionary<string, string[]>? ValidationErrors { get; init; }

    /// <summary>
    /// Gets the machine-readable error code of a failed response: the <c>code</c> member of its JSON problem body. Compare it ordinally with
    /// the codes the server documents, for example to tell a repeated create from any other conflict.
    /// </summary>
    /// <remarks>
    /// It is <see langword="null" /> when there is no usable code: the body is missing, is not a JSON object, is larger than the read limit,
    /// cannot be read, or its code is not a text of 1 to 128 visible ASCII characters. The server chooses the value, so do not show or log it unless it
    /// is one you know.
    /// </remarks>
    public string? ProblemCode { get; init; }

    /// <summary>
    /// Gets an optional diagnostic message. Mapper-generated failures use fixed messages; caller-supplied messages must exclude sensitive data.
    /// </summary>
    public string? Message { get; init; }

    /// <summary>
    /// Converts this outcome to one without a value, for a caller that only reports what happened. The value and its <see cref="ETag"/> are
    /// dropped.
    /// </summary>
    /// <returns>An outcome with the same kind, status, location, validation errors, problem code and message.</returns>
    public HttpOutcome WithoutValue() => new()
    {
        Kind = Kind,
        StatusCode = StatusCode,
        Location = Location,
        ValidationErrors = ValidationErrors,
        ProblemCode = ProblemCode,
        Message = Message,
    };

    /// <summary>
    /// Converts the value of a successful outcome to another type and keeps everything else of the outcome, such as a page contract that a
    /// grid reads as a slice. A failed outcome has no value to convert, so it keeps its kind, status, errors, problem code and message.
    /// </summary>
    /// <typeparam name="TResult">The type of the converted value.</typeparam>
    /// <param name="map">Converts the value; it must not return <see langword="null"/>.</param>
    /// <returns>An outcome of the same kind with the converted value, its entity tag and location when this one succeeded with a value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="map"/> is null, or it returned null.</exception>
    public HttpOutcome<TResult> Select<TResult>(Func<TValue, TResult> map)
    {
        ArgumentNullException.ThrowIfNull(map);

        return new HttpOutcome<TResult>
        {
            Kind = Kind,
            StatusCode = StatusCode,
            Value = Kind == HttpOutcomeKind.Succeeded && Value is { } value ? map(value) ?? throw new ArgumentNullException(nameof(map)) : default,
            ETag = ETag,
            Location = Location,
            ValidationErrors = ValidationErrors,
            ProblemCode = ProblemCode,
            Message = Message,
        };
    }
}
